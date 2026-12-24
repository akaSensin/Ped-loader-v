#pragma once

#include <string>

enum class LogLevel
{
    Error = 0,
    Warn = 1,
    Info = 2,
    Debug = 3
};

namespace Log
{
    void Init(const std::wstring& runtimeDirectory, LogLevel level);
    void SetLevel(LogLevel level);
    LogLevel Level();
    void Error(const char* format, ...);
    void Warn(const char* format, ...);
    void Info(const char* format, ...);
    void Debug(const char* format, ...);
}
