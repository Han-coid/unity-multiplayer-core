package com.online.framework.controller;

import java.io.IOException;
import javax.websocket.*;
import javax.websocket.server.ServerEndpoint;

import com.online.framework.config.ApplicationContextRegister;
import com.online.framework.service.MatchRelayService;
import lombok.extern.slf4j.Slf4j;
import org.springframework.stereotype.Component;

@ServerEndpoint("/websocket/MatchWebSocket")
@Slf4j
@Component
public class MatchWebSocket {
    private Session wsSession;
    private String connKey;
    private final Object writeLock = new Object();

    private MatchRelayService relayService() {
        return ApplicationContextRegister.getApplicationContext().getBean(MatchRelayService.class);
    }

    @OnOpen
    public void onOpen(Session session) {
        this.wsSession = session;
        this.connKey = "ws-match:" + session.getId();
        log.info("MatchWebSocket connected: {}", connKey);
    }

    @OnMessage
    public void onMessage(String message, Session session) {
        relayService().handlePacket(connKey, message, this::sendTextThreadSafe);
    }

    @OnClose
    public void onClose() {
        if (connKey != null) {
            relayService().handleDisconnect(connKey);
            log.info("MatchWebSocket closed: {}", connKey);
        }
    }

    @OnError
    public void onError(Session session, Throwable error) {
        log.warn("MatchWebSocket error ({}): {}", connKey, error.getMessage());
    }

    private void sendTextThreadSafe(String text) {
        if (wsSession == null || !wsSession.isOpen()) {
            return;
        }
        synchronized (writeLock) {
            try {
                if (wsSession.isOpen()) {
                    wsSession.getBasicRemote().sendText(text);
                }
            } catch (IOException e) {
                log.warn("MatchWebSocket send error: {}", e.getMessage());
            }
        }
    }
}
