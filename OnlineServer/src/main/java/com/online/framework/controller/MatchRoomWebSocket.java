package com.online.framework.controller;

import java.io.IOException;
import javax.websocket.*;
import javax.websocket.server.ServerEndpoint;

import com.online.framework.config.ApplicationContextRegister;
import com.online.framework.service.RoomManagerService;
import lombok.extern.slf4j.Slf4j;
import org.springframework.stereotype.Component;

@ServerEndpoint("/websocket/MatchRoomWebSocket")
@Slf4j
@Component
public class MatchRoomWebSocket {
    private Session wsSession;
    private String connKey;
    private final Object writeLock = new Object();

    private RoomManagerService roomManager() {
        return ApplicationContextRegister.getApplicationContext().getBean(RoomManagerService.class);
    }

    @OnOpen
    public void onOpen(Session session) {
        this.wsSession = session;
        this.connKey = "ws:" + session.getId();
        log.info("MatchRoomWebSocket connected: {}", connKey);
    }

    @OnMessage
    public void onMessage(String message, Session session) {
        roomManager().handleMessage(connKey, message, this::sendTextThreadSafe);
    }

    @OnClose
    public void onClose() {
        if (connKey != null) {
            roomManager().handleDisconnect(connKey);
            log.info("MatchRoomWebSocket closed: {}", connKey);
        }
    }

    @OnError
    public void onError(Session session, Throwable error) {
        log.warn("MatchRoomWebSocket error ({}): {}", connKey, error.getMessage());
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
                log.warn("MatchRoomWebSocket send error: {}", e.getMessage());
            }
        }
    }
}
