package com.online.framework;

import org.mybatis.spring.annotation.MapperScan;
import org.springframework.boot.SpringApplication;
import org.springframework.boot.autoconfigure.SpringBootApplication;
import org.springframework.boot.web.servlet.ServletComponentScan;

@SpringBootApplication
@ServletComponentScan
@MapperScan("com.online.framework.mapper")
public class OnlineServerApplication {
    public static void main(String[] args) {
        SpringApplication.run(OnlineServerApplication.class, args);
    }
}
