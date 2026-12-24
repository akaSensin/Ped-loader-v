#pragma once

#include <cstdint>
#include <string>
#include <vector>

struct PedEntry
{
    uint32_t Hash = 0;
    std::string Model;
    std::string Display;
    std::string Folder;
};

namespace PedIndex
{
    void Load(const std::wstring& path);
    const std::vector<PedEntry>& Entries();
    bool Empty();
    uint32_t Joaat(const std::string& text);
}
