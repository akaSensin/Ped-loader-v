#include "Config.h"

#include <algorithm>
#include <cctype>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <map>

#include "Log.h"

namespace
{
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

    bool TryParseInt(const std::string& text, int& value)
    {
        char* end = nullptr;
        long parsed = std::strtol(text.c_str(), &end, 10);
        if (end == text.c_str() || *end != '\0') return false;
        value = static_cast<int>(parsed);
        return true;
    }

    bool TryParseHexByte(const std::string& text, size_t offset, int& value)
    {
        if (offset + 2 > text.size()) return false;
        char* end = nullptr;
        std::string part = text.substr(offset, 2);
        long parsed = std::strtol(part.c_str(), &end, 16);
        if (end == part.c_str() || *end != '\0') return false;
        value = static_cast<int>(parsed);
        return true;
    }
}

DWORD VirtualKeyFromName(const std::string& name)
{
    std::string key = Upper(Trim(name));
    if (key.empty()) return 0;

    if (key.size() == 1)
    {
        char c = key[0];
        if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return static_cast<DWORD>(c);
    }

    static const std::map<std::string, DWORD> keys = {
        { "BACKSPACE", VK_BACK }, { "TAB", VK_TAB }, { "ENTER", VK_RETURN }, { "RETURN", VK_RETURN },
        { "SHIFT", VK_SHIFT }, { "LSHIFT", VK_LSHIFT }, { "RSHIFT", VK_RSHIFT },
        { "CTRL", VK_CONTROL }, { "LCTRL", VK_LCONTROL }, { "RCTRL", VK_RCONTROL },
        { "ALT", VK_MENU }, { "LALT", VK_LMENU }, { "RALT", VK_RMENU },
        { "PAUSE", VK_PAUSE }, { "CAPSLOCK", VK_CAPITAL }, { "ESC", VK_ESCAPE }, { "ESCAPE", VK_ESCAPE },
        { "SPACE", VK_SPACE }, { "PAGEUP", VK_PRIOR }, { "PGUP", VK_PRIOR },
        { "PAGEDOWN", VK_NEXT }, { "PGDN", VK_NEXT }, { "END", VK_END }, { "HOME", VK_HOME },
        { "LEFT", VK_LEFT }, { "UP", VK_UP }, { "RIGHT", VK_RIGHT }, { "DOWN", VK_DOWN },
        { "INSERT", VK_INSERT }, { "INS", VK_INSERT }, { "DELETE", VK_DELETE }, { "DEL", VK_DELETE },
        { "NUMPAD0", VK_NUMPAD0 }, { "NUMPAD1", VK_NUMPAD1 }, { "NUMPAD2", VK_NUMPAD2 },
        { "NUMPAD3", VK_NUMPAD3 }, { "NUMPAD4", VK_NUMPAD4 }, { "NUMPAD5", VK_NUMPAD5 },
        { "NUMPAD6", VK_NUMPAD6 }, { "NUMPAD7", VK_NUMPAD7 }, { "NUMPAD8", VK_NUMPAD8 },
        { "NUMPAD9", VK_NUMPAD9 }, { "MULTIPLY", VK_MULTIPLY }, { "ADD", VK_ADD },
        { "SUBTRACT", VK_SUBTRACT }, { "DECIMAL", VK_DECIMAL }, { "DIVIDE", VK_DIVIDE },
        { "NUMLOCK", VK_NUMLOCK }, { "SCROLLLOCK", VK_SCROLL }
    };

    auto it = keys.find(key);
    if (it != keys.end()) return it->second;

    if (key.size() >= 2 && key[0] == 'F')
    {
        int number = 0;
        if (TryParseInt(key.substr(1), number) && number >= 1 && number <= 12)
        {
            return static_cast<DWORD>(VK_F1 + number - 1);
        }
    }

    return 0;
}

namespace Config
{
    bool TryParseColor(const std::string& text, COLORREF& color)
    {
        std::string value = Trim(text);
        if (!value.empty() && value[0] == '#') value = value.substr(1);

        if (value.size() != 6) return false;

        int r, g, b;
        if (!TryParseHexByte(value, 0, r)) return false;
        if (!TryParseHexByte(value, 2, g)) return false;
        if (!TryParseHexByte(value, 4, b)) return false;

        color = RGB(r, g, b);
        return true;
    }

    std::string FormatColor(COLORREF color)
    {
        char buffer[16];
        snprintf(buffer, sizeof(buffer), "%02X%02X%02X",
                 GetRValue(color), GetGValue(color), GetBValue(color));
        return buffer;
    }

    PedLoaderConfig Load(const std::wstring& path)
    {
        PedLoaderConfig config;

        std::error_code ec;
        if (!std::filesystem::exists(std::filesystem::path(path), ec))
        {
            Log::Warn("PedLoader.ini was not found; using defaults (menu key L).");
            return config;
        }

        std::ifstream stream{ std::filesystem::path(path) };
        if (!stream.is_open())
        {
            Log::Warn("PedLoader.ini could not be opened; using defaults (menu key L).");
            return config;
        }

        std::string line;
        int lineNumber = 0;
        while (std::getline(stream, line))
        {
            lineNumber++;
            std::string text = Trim(line);
            if (text.empty() || text[0] == ';' || text[0] == '#' || text[0] == '[') continue;

            auto split = text.find('=');
            if (split == std::string::npos) continue;

            std::string key = Upper(Trim(text.substr(0, split)));
            std::string value = Trim(text.substr(split + 1));

            if (key == "MENUKEY" || key == "MENUKEY2")
            {
                DWORD vk = VirtualKeyFromName(value);
                if (vk == 0 && !value.empty())
                {
                    Log::Warn("PedLoader.ini line %d: unknown key '%s'.", lineNumber, value.c_str());
                    continue;
                }

                if (key == "MENUKEY") config.MenuKey = vk;
                else config.MenuKey2 = vk;
            }
            else if (key == "LOGLEVEL")
            {
                std::string level = Upper(value);
                if (level == "ERROR") config.LogLevelValue = LogLevel::Error;
                else if (level == "WARN" || level == "WARNING") config.LogLevelValue = LogLevel::Warn;
                else if (level == "DEBUG") config.LogLevelValue = LogLevel::Debug;
                else config.LogLevelValue = LogLevel::Info;
            }
            else if (key == "SPAWNDISTANCE")
            {
                char* end = nullptr;
                float distance = std::strtof(value.c_str(), &end);
                if (end != value.c_str())
                {
                    config.SpawnDistance = std::max(1.0f, std::min(10.0f, distance));
                }
            }
            else if (key == "LANGUAGE")
            {
                config.Lang = Localize::ParseLanguage(Upper(value) == "EN" ? "en" :
                                                      Upper(value) == "AR" ? "ar" :
                                                      Upper(value) == "RU" ? "ru" :
                                                      Upper(value) == "ES" ? "es" :
                                                      Upper(value) == "DE" ? "de" :
                                                      Upper(value) == "PT" ? "pt" :
                                                      Upper(value) == "ZH" ? "zh" : value);
            }
            else if (key == "ACCENTCOLOR")
            {
                COLORREF color;
                if (TryParseColor(value, color)) config.Accent = color;
                else Log::Warn("PedLoader.ini line %d: invalid AccentColor '%s' (expected RRGGBB).", lineNumber, value.c_str());
            }
            else if (key == "TEXTCOLOR")
            {
                COLORREF color;
                if (TryParseColor(value, color)) config.TextColor = color;
                else Log::Warn("PedLoader.ini line %d: invalid TextColor '%s' (expected RRGGBB).", lineNumber, value.c_str());
            }
            else if (key == "BACKGROUNDCOLOR")
            {
                COLORREF color;
                if (TryParseColor(value, color)) config.Background = color;
                else Log::Warn("PedLoader.ini line %d: invalid BackgroundColor '%s' (expected RRGGBB).", lineNumber, value.c_str());
            }
            else if (key == "AUTOSPAWN")
            {
                config.AutoSpawn.clear();
                std::string current;
                for (char c : value)
                {
                    if (c == ',' || c == ';')
                    {
                        if (!Trim(current).empty()) config.AutoSpawn.push_back(Trim(current));
                        current.clear();
                    }
                    else current.push_back(c);
                }
                if (!Trim(current).empty()) config.AutoSpawn.push_back(Trim(current));
            }
            else if (key == "AUTOSPAWNROLE")
            {
                std::string role = Upper(value);
                if (role == "FOLLOWER") config.AutoSpawnRole = CompanionRole::Follower;
                else if (role == "GUARD") config.AutoSpawnRole = CompanionRole::Guard;
                else config.AutoSpawnRole = CompanionRole::None;
            }
            else if (key == "AUTOSPAWNAKED")
            {
                config.AutoSpawnNaked = Upper(value) == "TRUE" || value == "1";
            }
            else if (key == "SHOWHINTS")
            {
                config.ShowHints = Upper(value) == "TRUE" || value == "1";
            }
            else if (key == "CAMERAMOTION")
            {
                // "static" or "bob"
                config.CameraBob = Upper(value) == "BOB";
            }
            else if (key == "CAMERADISTANCE")
            {
                char* end = nullptr;
                float scale = std::strtof(value.c_str(), &end);
                if (end != value.c_str())
                {
                    config.CameraDistance = std::max(0.4f, std::min(3.0f, scale));
                }
            }
            else if (key == "MAXSPAWNED")
            {
                char* end = nullptr;
                long limit = std::strtol(value.c_str(), &end, 10);
                if (end != value.c_str())
                {
                    config.MaxSpawned = static_cast<int>(std::max(1L, std::min(40L, limit)));
                }
            }
        }

        if (config.MenuKey == 0) config.MenuKey = 'L';

        return config;
    }
}
