#include "PedIndex.h"

#include <algorithm>
#include <cctype>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <sstream>

#include "Log.h"

namespace
{
    std::vector<PedEntry> g_entries;

    std::string Trim(const std::string& text)
    {
        size_t start = 0;
        while (start < text.size() && std::isspace(static_cast<unsigned char>(text[start]))) start++;
        size_t end = text.size();
        while (end > start && std::isspace(static_cast<unsigned char>(text[end - 1]))) end--;
        return text.substr(start, end - start);
    }

    std::vector<std::string> Split(const std::string& text, char delimiter)
    {
        std::vector<std::string> parts;
        std::string current;
        for (char c : text)
        {
            if (c == delimiter)
            {
                parts.push_back(current);
                current.clear();
            }
            else
            {
                current.push_back(c);
            }
        }
        parts.push_back(current);
        return parts;
    }
}

namespace PedIndex
{
    uint32_t Joaat(const std::string& text)
    {
        uint32_t hash = 0;
        for (unsigned char c : text)
        {
            unsigned char lower = static_cast<unsigned char>(std::tolower(c));
            hash += lower;
            hash += hash << 10;
            hash ^= hash >> 6;
        }
        hash += hash << 3;
        hash ^= hash >> 11;
        hash += hash << 15;
        return hash;
    }

    void Load(const std::wstring& path)
    {
        g_entries.clear();

        std::error_code ec;
        if (!std::filesystem::exists(std::filesystem::path(path), ec))
        {
            Log::Error("peds.index was not found. Run PedLoader.Install.exe first.");
            return;
        }

        std::ifstream stream{ std::filesystem::path(path) };
        if (!stream.is_open())
        {
            Log::Error("peds.index could not be opened.");
            return;
        }

        std::string line;
        int lineNumber = 0;
        while (std::getline(stream, line))
        {
            lineNumber++;
            std::string text = Trim(line);
            if (text.empty() || text[0] == '#') continue;

            auto parts = Split(text, '|');
            if (parts.size() < 4)
            {
                Log::Warn("peds.index line %d is malformed and was skipped.", lineNumber);
                continue;
            }

            PedEntry entry;
            entry.Model = Trim(parts[1]);
            entry.Display = Trim(parts[2]);
            entry.Folder = Trim(parts[3]);

            std::string hashText = Trim(parts[0]);
            if (hashText.size() > 2 && hashText[0] == '0' && (hashText[1] == 'x' || hashText[1] == 'X'))
            {
                hashText = hashText.substr(2);
            }

            char* end = nullptr;
            unsigned long parsed = std::strtoul(hashText.c_str(), &end, 16);
            entry.Hash = (end != hashText.c_str() && *end == '\0') ? static_cast<uint32_t>(parsed) : 0;

            if (entry.Model.empty())
            {
                Log::Warn("peds.index line %d has no model name and was skipped.", lineNumber);
                continue;
            }

            if (entry.Display.empty()) entry.Display = entry.Model;
            if (entry.Hash == 0) entry.Hash = Joaat(entry.Model);

            g_entries.push_back(entry);
        }

        std::sort(g_entries.begin(), g_entries.end(), [](const PedEntry& a, const PedEntry& b)
        {
            std::string left = a.Display;
            std::string right = b.Display;
            std::transform(left.begin(), left.end(), left.begin(), [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
            std::transform(right.begin(), right.end(), right.begin(), [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
            return left < right;
        });

        Log::Info("Loaded %d ped(s) from peds.index.", static_cast<int>(g_entries.size()));
    }

    const std::vector<PedEntry>& Entries() { return g_entries; }
    bool Empty() { return g_entries.empty(); }
}
