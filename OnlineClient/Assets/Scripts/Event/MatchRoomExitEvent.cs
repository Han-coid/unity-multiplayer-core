public class MatchRoomExitEvent {
    public int code;
    public string reason;

    public MatchRoomExitEvent(int code = 200, string reason = "") {
        this.code = code;
        this.reason = reason;
    }
}