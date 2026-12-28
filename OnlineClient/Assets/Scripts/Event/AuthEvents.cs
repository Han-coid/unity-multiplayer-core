public class LoginSuccEvent {
}

public class LoginFailEvent {
    public long code;
    public string message;

    public LoginFailEvent(long code, string message) {
        this.code = code;
        this.message = message;
    }
}

public class RegisterSuccEvent {
}

public class RegisterFailEvent {
    public long code;
    public string message;

    public RegisterFailEvent(long code, string message) {
        this.code = code;
        this.message = message;
    }
}

public class ChangePasswordResultEvent {
    public bool success;
    public long code;
    public string message;

    public ChangePasswordResultEvent(bool success, long code, string message) {
        this.success = success;
        this.code = code;
        this.message = message;
    }
}