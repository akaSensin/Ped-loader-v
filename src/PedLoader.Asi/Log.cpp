#include "Log.h"

#include <windows.h>
#include <cstdarg>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <mutex>

namespace
{
    std::mutex g_mutex;
    std::ofstream g_file;
    LogLevel g_level = LogLevel::Info;

    const char* LevelName(LogLevel level)
    {
        switch (level)
        {
        case LogLevel::Error: return "ERROR";
        case LogLevel::Warn: return "WARN";
        case LogLevel::Debug: return "DEBUG";
        default: return "INFO";
        }
    }

    void Write(LogLevel level, const char* format, va_list args)
    {
        if (static_cast<int>(level) > static_cast<int>(g_level)) return;

        char message[2048];
        vsnprintf(message, sizeof(message), format, args);

        SYSTEMTIME st;
        GetLocalTime(&st);

        char line[2300];
        snprintf(line, sizeof(line), "[%02d:%02d:%02d] [%s] %s",
            st.wHour, st.wMinute, st.wSecond, LevelName(level), message);

        std::lock_guard<std::mutex> lock(g_mutex);
        if (g_file.is_open())
        {
            g_file << line << "\r\n";
            g_file.flush();
        }
#ifdef _DEBUG
        OutputDebugStringA(line);
        OutputDebugStringA("\n");
#endif
    }
}

namespace Log
{
    void Init(const std::wstring& runtimeDirectory, LogLevel level)
    {
        std::lock_guard<std::mutex> lock(g_mutex);
        g_level = level;

        std::error_code ec;
        std::filesystem::path dir(runtimeDirectory);
        std::filesystem::create_directories(dir, ec);
        if (ec)
        {
#ifdef _DEBUG
            OutputDebugStringA("PedLoader: could not create the PedLoader folder.\n");
#endif
            return;
        }

        auto logPath = dir / L"PedLoader.log";
        auto oldPath = dir / L"PedLoader.old.log";

        std::filesystem::remove(oldPath, ec);
        std::filesystem::rename(logPath, oldPath, ec);

        g_file.open(logPath, std::ios::out | std::ios::app);
        if (!g_file.is_open())
        {
#ifdef _DEBUG
            OutputDebugStringA("PedLoader: could not open PedLoader.log.\n");
#endif
            return;
        }

        SYSTEMTIME st;
        GetLocalTime(&st);
        g_file << "============================================================\r\n";
        g_file << "PedLoader started " << st.wYear << "-" << st.wMonth << "-" << st.wDay
               << " " << st.wHour << ":" << st.wMinute << ":" << st.wSecond << "\r\n";
        g_file.flush();
    }

    void SetLevel(LogLevel level)
    {
        std::lock_guard<std::mutex> lock(g_mutex);
        g_level = level;
    }
    LogLevel Level() { return g_level; }

    void Error(const char* format, ...)
    {
        va_list args;
        va_start(args, format);
        Write(LogLevel::Error, format, args);
        va_end(args);
    }

    void Warn(const char* format, ...)
    {
        va_list args;
        va_start(args, format);
        Write(LogLevel::Warn, format, args);
        va_end(args);
    }

    void Info(const char* format, ...)
    {
        va_list args;
        va_start(args, format);
        Write(LogLevel::Info, format, args);
        va_end(args);
    }

    void Debug(const char* format, ...)
    {
        va_list args;
        va_start(args, format);
        Write(LogLevel::Debug, format, args);
        va_end(args);
    }
}
