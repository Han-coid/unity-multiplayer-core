package com.online.framework.controller;

import java.util.concurrent.atomic.AtomicBoolean;

import cn.hutool.json.JSONObject;
import com.online.framework.service.MatchRelayService;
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
 * 局内实时同步 KCP 端点（UDP 50001）：
 * 修复原版 @Scope("prototype") 每次请求重复绑定端口、以及单实例共享 uKcp / id 字段导致的多人状态互相覆盖问题。
 * 与 MatchWebSocket 共享 MatchRelayService，支持 WebSocket 与 KCP 同场次跨协议同步。
 */
@RestController
@Slf4j
@RequestMapping(value = "/v2/KCP")
public class KCPRttController implements KcpListener {
    private static final int MATCH_KCP_PORT = 50001;
    private final AtomicBoolean initialized = new AtomicBoolean(false);

    @Autowired
    private MatchRelayService matchRelayService;

    @PostMapping(value = "/RttServer")
    public Object startMatchKcpIfNeeded() {
        if (initialized.compareAndSet(false, true)) {
            initKcpServer();
            log.info("KCPRttController started on UDP port {}", MATCH_KCP_PORT);
        }
        JSONObject data = new JSONObject();
        data.set("KCP", "RttServer:" + MATCH_KCP_PORT);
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
        kcpServer.init(this, channelConfig, MATCH_KCP_PORT);
    }

    private static String keyOf(Ukcp kcp) {
        return "kcp-match:" + System.identityHashCode(kcp);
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
        log.info("Match KCP connected: {}", keyOf(uKcp));
    }

    @Override
    public void handleReceive(ByteBuf buf, Ukcp kcp) {
        String raw = buf.toString(CharsetUtil.UTF_8);
        matchRelayService.handlePacket(keyOf(kcp), raw, text -> writeKcp(kcp, text));
    }

    @Override
    public void handleException(Throwable ex, Ukcp kcp) {
        log.warn("Match KCP exception ({}): {}", keyOf(kcp), ex.getMessage());
    }

    @Override
    public void handleClose(Ukcp uKcp) {
        String key = keyOf(uKcp);
        matchRelayService.handleDisconnect(key);
        log.info("Match KCP closed: {}", key);
    }
}
