# STM32 Platform Adapters

این پوشه شامل adapterهای غیر DSP است. این فایل‌ها به core DSP وابسته نیستند و برای firmware واقعی استفاده می‌شوند.

## فایل‌ها

```text
ffta_stm32_memory.h
    alignment، section placement و cache helpers

ffta_stm32_uart_export.h/.c
    callback برای Export روی UART HAL

ffta_stm32_lwip_udp_export.h/.c
    callback برای Export روی UDP/lwIP
```

## قانون معماری

Core کتابخانه نباید مستقیماً HAL، UART، Ethernet یا فایل سیستم را include کند. Platform adapterها این وابستگی‌ها را در لایه بیرونی نگه می‌دارند.
