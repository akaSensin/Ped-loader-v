#pragma once

#include <windows.h>
#include <string>
#include <vector>

/// Line-preserving writer for PedLoader.ini. Only the keys handed to Save() are
/// rewritten; comments, ordering and unknown keys survive untouched.
namespace IniFile
{
    void SetPath(const std::wstring& path);

    std::string Read(const std::string& key, const std::string& fallback = std::string());

    bool Save(const std::vector<std::pair<std::string, std::string>>& values);

    std::string ColourToHex(COLORREF colour);
}
