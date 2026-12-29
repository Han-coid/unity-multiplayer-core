public class MatchRoomCreateOrJoinFailEvent {
    public int code;
    public string reason;

    public MatchRoomCreateOrJoinFailEvent(int code = -1, string reason = "") {
        this.code = code;
        this.reason = reason;
    }
}