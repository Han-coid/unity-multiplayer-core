package com.online.framework.controller;

import java.util.concurrent.atomic.AtomicBoolean;

import cn.hutool.json.JSONObject;
import com.online.framework.service.RoomManagerService;
import io.netty.buffer.ByteBuf;
import io.netty.buffer.Unpooled;
import io.netty.util.CharsetUtil;
import kcp.ChannelConfig;
import kcp.KcpListener;
import kcp.KcpServer;
import kcp.Ukcp;
import lombok.extern.slf4j.Slf4j;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.web.bind.annotation.PostMapping;
import org.springframework.web.bind.annotation.RequestMapping;
import org.springframework.web.bind.annotation.RestController;

/**
 * 房间信令 KCP 端点（UDP 50002）：
 * 单例 RestController + AtomicBoolean 保证端口仅绑定一次，
 * 与 MatchRoomWebSocket 共享 RoomManagerService，支持跨协议同房互通。
 */
@RestController
@Slf4j
@RequestMapping(value = "/v2/KCP")
public class MatchRoomKCPController implements KcpListener {
    private static final int ROOM_KCP_PORT = 50002;
    private final AtomicBoolean initialized = new AtomicBoolean(false);

    @Autowired
    private RoomManagerService roomManagerService;

    @PostMapping(value = "/MatchRoom")
    public Object startRoomKcpIfNeeded() {
        if (initialized.compareAndSet(false, true)) {
            initKcpServer();
            log.info("MatchRoomKCPController started on UDP port {}", ROOM_KCP_PORT);
        }
        JSONObject data = new JSONObject();
        data.set("KCP", "MatchRoom:" + ROOM_KCP_PORT);
        return data;
    }

    private void initKcpServer() {
        ChannelConfig channelConfig = new ChannelConfig();
        channelConfig.nodelay(true, 10, 2, true);
        channelConfig.setSndwnd(64);
        channelConfig.setRcvwnd(64);
        channelConfig.setMtu(512);
        channelConfig.setAckNoDelay(true);
        channelConfig.setTimeoutMillis(10000);
        channelConfig.setCrc32Check(false);
        KcpServer kcpServer = new KcpServer();
        kcpServer.init(this, channelConfig, ROOM_KCP_PORT);
    }

    private static String keyOf(Ukcp kcp) {
        return "kcp-room:" + System.identityHashCode(kcp);
    }

    private static void writeKcp(Ukcp kcp, String text) {
        if (kcp == null || !kcp.isActive()) {
            return;
        }
        byte[] bytes = text.getBytes(CharsetUtil.UTF_8);
        ByteBuf buf = Unpooled.copiedBuffer(bytes);
        kcp.write(buf);
    }

    @Override
    public void onConnected(Ukcp uKcp) {
        log.info("MatchRoom KCP connected: {}", keyOf(uKcp));
    }

    @Override
    public void handleReceive(ByteBuf buf, Ukcp kcp) {
        String raw = buf.toString(CharsetUtil.UTF_8);
        roomManagerService.handleMessage(keyOf(kcp), raw, text -> writeKcp(kcp, text));
    }

    @Override
    public void handleException(Throwable ex, Ukcp kcp) {
        log.warn("MatchRoom KCP exception ({}): {}", keyOf(kcp), ex.getMessage());
    }

    @Override
    public void handleClose(Ukcp uKcp) {
        String key = keyOf(uKcp);
        roomManagerService.handleDisconnect(key);
        log.info("MatchRoom KCP closed: {}", key);
    }
}
