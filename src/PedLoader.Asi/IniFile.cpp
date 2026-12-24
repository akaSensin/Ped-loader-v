#include "IniFile.h"

#include <algorithm>
#include <cctype>
#include <cstdio>
#include <filesystem>
#include <fstream>

#include "Log.h"

namespace
{
    std::wstring g_path;
    std::vector<std::string> g_lines;
    bool g_loaded = false;

    std::string Trim(const std::string& text)
    {
        size_t start = 0;
        while (start < text.size() && std::isspace(static_cast<unsigned char>(text[start]))) start++;
        size_t end = text.size();
        while (end > start && std::isspace(static_cast<unsigned char>(text[end - 1]))) end--;
        return text.substr(start, end - start);
    }

    std::string Upper(std::string text)
    {
        std::transform(text.begin(), text.end(), text.begin(),
            [](unsigned char c) { return static_cast<char>(std::toupper(c)); });
        return text;
    }

    void Load()
    {
        if (g_loaded) return;
        g_loaded = true;

        g_lines.clear();
        if (g_path.empty()) return;

        std::ifstream stream{ std::filesystem::path(g_path) };
        if (!stream.is_open()) return;

        std::string line;
        while (std::getline(stream, line))
        {
            if (!line.empty() && line.back() == '\r') line.pop_back();
            g_lines.push_back(line);
        }
    }

    bool KeyMatches(const std::string& line, const std::string& key)
    {
        std::string trimmed = Trim(line);
        if (trimmed.empty() || trimmed[0] == ';' || trimmed[0] == '#' || trimmed[0] == '[') return false;

        auto split = trimmed.find('=');
        if (split == std::string::npos) return false;

        return Upper(Trim(trimmed.substr(0, split))) == Upper(key);
    }
}

namespace IniFile
{
    void SetPath(const std::wstring& path)
    {
        g_path = path;
        g_loaded = false;
        g_lines.clear();
    }

    std::string Read(const std::string& key, const std::string& fallback)
    {
        Load();

        for (const auto& line : g_lines)
        {
            if (!KeyMatches(line, key)) continue;

            std::string trimmed = Trim(line);
            auto split = trimmed.find('=');
            if (split == std::string::npos) return fallback;
            return Trim(trimmed.substr(split + 1));
        }

        return fallback;
    }

    bool Save(const std::vector<std::pair<std::string, std::string>>& values)
    {
        Load();

        if (g_path.empty()) return false;

        for (const auto& pair : values)
        {
            bool replaced = false;

            for (auto& line : g_lines)
            {
                if (!KeyMatches(line, pair.first)) continue;
                line = pair.first + "=" + pair.second;
                replaced = true;
                break;
            }

            if (!replaced) g_lines.push_back(pair.first + "=" + pair.second);
        }

        std::error_code ec;
        std::filesystem::path path(g_path);
        std::filesystem::create_directories(path.parent_path(), ec);

        std::ofstream stream(path, std::ios::out | std::ios::trunc);
        if (!stream.is_open())
        {
            Log::Error("Could not write %ls", g_path.c_str());
            return false;
        }

        for (const auto& line : g_lines) stream << line << "\r\n";
        stream.flush();

        Log::Info("Saved PedLoader.ini settings.");
        return true;
    }

    std::string ColourToHex(COLORREF colour)
    {
        char buffer[16];
        snprintf(buffer, sizeof(buffer), "%02X%02X%02X",
                 GetRValue(colour), GetGValue(colour), GetBValue(colour));
        return buffer;
    }
}
