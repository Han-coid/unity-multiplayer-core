package com.online.framework.controller;

import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.concurrent.atomic.AtomicInteger;
import javax.websocket.*;
import javax.websocket.server.ServerEndpoint;

import com.online.framework.config.ApplicationContextRegister;
import com.online.framework.service.MatchRelayService;
import lombok.extern.slf4j.Slf4j;
import org.springframework.stereotype.Component;

/**
 * 局内 WebSocket 端点：
 * 使用有界非阻塞异步发送队列（getAsyncRemote + 单在途 SendHandler），
 * 防止千人并发下慢连接阻塞 match-sync-tick 线程或触发内存堆积。
 */
@ServerEndpoint("/websocket/MatchWebSocket")
@Slf4j
@Component
public class MatchWebSocket {
    private static final int MAX_PENDING_MESSAGES = 32;

    private volatile Session wsSession;
    private String connKey;
    private final ConcurrentLinkedQueue<String> sendQueue = new ConcurrentLinkedQueue<>();
    private final AtomicInteger queueSize = new AtomicInteger(0);
    private final AtomicBoolean sending = new AtomicBoolean(false);

    private MatchRelayService relayService() {
        return ApplicationContextRegister.getApplicationContext().getBean(MatchRelayService.class);
    }

    @OnOpen
    public void onOpen(Session session) {
        this.wsSession = session;
        this.connKey = "ws-match:" + session.getId();
        // 避免单条慢写无限等待
        session.getAsyncRemote().setSendTimeout(2000L);
        log.info("MatchWebSocket connected: {}", connKey);
    }

    @OnMessage
    public void onMessage(String message, Session session) {
        relayService().handlePacket(connKey, message, this::sendTextAsync);
    }

    @OnClose
    public void onClose() {
        clearQueue();
        if (connKey != null) {
            relayService().handleDisconnect(connKey);
            log.info("MatchWebSocket closed: {}", connKey);
        }
    }

    @OnError
    public void onError(Session session, Throwable error) {
        clearQueue();
        log.warn("MatchWebSocket error ({}): {}", connKey, error.getMessage());
    }

    private void sendTextAsync(String text) {
        Session session = this.wsSession;
        if (session == null || !session.isOpen() || text == null) {
            return;
        }
        sendQueue.offer(text);
        if (queueSize.incrementAndGet() > MAX_PENDING_MESSAGES) {
            // 队列满时丢弃最旧消息，防止慢连接 OOM 或阻塞广播线程
            while (queueSize.get() > MAX_PENDING_MESSAGES && sendQueue.poll() != null) {
                queueSize.decrementAndGet();
            }
        }
        drainSendQueue();
    }

    private void drainSendQueue() {
        if (!sending.compareAndSet(false, true)) {
            return;
        }
        Session session = this.wsSession;
        if (session == null || !session.isOpen()) {
            sending.set(false);
            clearQueue();
            return;
        }
        String next = sendQueue.poll();
        if (next == null) {
            sending.set(false);
            if (!sendQueue.isEmpty()) {
                drainSendQueue();
            }
            return;
        }
        queueSize.decrementAndGet();
        try {
            session.getAsyncRemote().sendText(next, result -> {
                if (!result.isOK() && result.getException() != null) {
                    log.debug("MatchWebSocket async send failed ({}): {}", connKey, result.getException().getMessage());
                }
                sending.set(false);
                if (!sendQueue.isEmpty()) {
                    drainSendQueue();
                }
            });
        } catch (RuntimeException e) {
            sending.set(false);
            log.debug("MatchWebSocket async send exception ({}): {}", connKey, e.getMessage());
        }
    }

    private void clearQueue() {
        sendQueue.clear();
        queueSize.set(0);
    }
}
