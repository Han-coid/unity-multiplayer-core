public class NetworkBreakLineEvent {
}

public class NetworkReconnectFailedEvent {
}

public class MatchReconnectedEvent {
    public int cid;
    public MatchSyncMode syncMode;

    public MatchReconnectedEvent(int cid, MatchSyncMode syncMode) {
        this.cid = cid;
        this.syncMode = syncMode;
    }
}
