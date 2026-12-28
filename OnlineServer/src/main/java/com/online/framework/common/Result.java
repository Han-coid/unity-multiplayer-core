package com.online.framework.common;

import lombok.Data;

import java.io.Serializable;
import java.util.Optional;

@Data
public class Result<T> implements Serializable {
    private boolean success;
    private int code;
    private String msg;
    private T data;
    private long timestamp;

    public Result() {
        this.timestamp = System.currentTimeMillis();
    }

    public static <T> Result<T> success() {
        return success(null);
    }

    public static <T> Result<T> success(T data) {
        return success(ResultCode.RC200.getMessage(), data);
    }

    public static <T> Result<T> success(String message) {
        return success(message, null);
    }

    public static <T> Result<T> success(String message, T data) {
        return success(ResultCode.RC200.getCode(), message, data);
    }

    public static <T> Result<T> success(int code, String message) {
        return success(code, message, null);
    }

    public static <T> Result<T> success(int code, String message, T data) {
        Result<T> result = new Result<>();
        result.setCode(code);
        result.setMsg(message);
        result.setSuccess(true);
        result.setData(Optional.ofNullable(data).orElse(null));
        return result;
    }

    public static <T> Result<T> failure() {
        return failure(ResultCode.RC999);
    }

    public static <T> Result<T> failure(String message) {
        return failure(message, null);
    }

    public static <T> Result<T> failure(ResultCode rc) {
        return failure(rc.getCode(), rc.getMessage(), null);
    }

    public static <T> Result<T> failure(ResultCode rc, String msg) {
        return failure(rc.getCode(), msg, null);
    }

    public static <T> Result<T> failure(String message, T data) {
        return failure(ResultCode.RC999.getCode(), message, data);
    }

    public static <T> Result<T> failure(int code, String message) {
        return failure(code, message, null);
    }

    public static <T> Result<T> failure(int code, String message, T data) {
        Result<T> result = new Result<>();
        result.setCode(code);
        result.setMsg(message);
        result.setSuccess(false);
        result.setData(Optional.ofNullable(data).orElse(null));
        return result;
    }
}
