#include "Animations.h"

#include <windows.h>
#include <filesystem>
#include <fstream>

#include "Log.h"
#include "natives.h"
#include "types.h"

namespace
{
    std::vector<AnimEntry> g_list;

    struct Pending
    {
        bool Active = false;
        int Ped = 0;
        int Index = -1;
        DWORD StartedAt = 0;
        DWORD LastRequest = 0;
    };

    Pending g_pending;
    char g_status[160] = { 0 };

    const DWORD DictTimeout = 8000;

    // Common ambient animations. These are ambient/scripted dictionaries that
    // ship with the base game; a wrong name simply does nothing and is logged.
    const AnimEntry g_builtin[] =
    {
        { "amb@world_human_stand_mobile@male@text@base", "base", "Phone call" },
        { "amb@world_human_smoking@male@idle_a", "idle_a", "Smoke" },
        { "amb@world_human_drinking@coffee@male@idle_a", "idle_a", "Drink coffee" },
        { "amb@world_human_bum_standing@twitchy@idle_a", "idle_a", "Twitchy idle" },
        { "amb@world_human_cop_idle@base", "base", "Cop idle" },
        { "amb@world_human_guard_stand_guard@base", "base", "Guard stand" },
        { "amb@world_human_push_ups@male@idle_a", "idle_a", "Push ups" },
        { "amb@world_human_sit_forward@base", "base", "Sit forward" },
        { "amb@world_human_leaning@male@wall@back@foot_up@idle_a", "idle_a", "Lean on wall" },
        { "amb@world_human_car_park_attendant@male@idle_a", "idle_a", "Wave traffic" },

        // Online emotes. These dictionaries ship with the base game, so they work
        // even when animations.txt is deleted.
        { "anim@mp_player_intuppersalute", "idle_a", "Emote: Salute" },
        { "anim@mp_player_intupperair_guitar", "idle_a", "Emote: Air guitar" },
        { "anim@mp_player_intupperair_drums", "idle_a", "Emote: Air drums" },
        { "anim@mp_player_intupperair_synth", "idle_a", "Emote: Air synth" },
        { "anim@mp_player_intupperblow_kiss", "idle_a", "Emote: Blow kiss" },
        { "anim@mp_player_intupperknuckle_crunch", "idle_a", "Emote: Knuckle crunch" },
        { "anim@mp_player_intupperrock", "idle_a", "Emote: Rock" },
        { "anim@mp_player_intupperface_palm", "idle_a", "Emote: Face palm" },
        { "anim@mp_player_intcelebrationmale@air_shagging", "air_shagging", "Celebrate: Air shagging" },
        { "anim@mp_player_intcelebrationfemale@dock", "dock", "Celebrate: Dock" }
    };

    std::string Trim(const std::string& text)
    {
        size_t start = 0;
        while (start < text.size() && static_cast<unsigned char>(text[start]) <= ' ') start++;
        size_t end = text.size();
        while (end > start && static_cast<unsigned char>(text[end - 1]) <= ' ') end--;
        return text.substr(start, end - start);
    }

    void AddBuiltin()
    {
        int count = static_cast<int>(sizeof(g_builtin) / sizeof(g_builtin[0]));
        for (int i = 0; i < count; i++) g_list.push_back(g_builtin[i]);
    }
}

namespace Animations
{
    void Load(const std::wstring& runtimeDirectory)
    {
        g_list.clear();

        std::filesystem::path path = std::filesystem::path(runtimeDirectory) / L"animations.txt";

        std::error_code ec;
        if (!std::filesystem::exists(path, ec))
        {
            AddBuiltin();
            Log::Info("animations.txt not found; using %d built-in animations.",
                static_cast<int>(g_list.size()));
            return;
        }

        std::ifstream stream(path);
        if (!stream.is_open())
        {
            AddBuiltin();
            Log::Warn("animations.txt could not be opened; using built-ins.");
            return;
        }

        std::string line;
        while (std::getline(stream, line))
        {
            std::string text = Trim(line);
            if (text.empty() || text[0] == ';' || text[0] == '#') continue;

            // dictionary|clip|label   (label is optional)
            auto first = text.find('|');
            if (first == std::string::npos) continue;
            auto second = text.find('|', first + 1);

            AnimEntry entry;
            entry.Dictionary = Trim(text.substr(0, first));
            entry.Clip = second == std::string::npos
                ? Trim(text.substr(first + 1))
                : Trim(text.substr(first + 1, second - first - 1));
            entry.Label = second == std::string::npos
                ? entry.Clip
                : Trim(text.substr(second + 1));

            if (entry.Dictionary.empty() || entry.Clip.empty()) continue;
            if (entry.Label.empty()) entry.Label = entry.Clip;

            g_list.push_back(entry);
        }

        if (g_list.empty())
        {
            AddBuiltin();
            Log::Warn("animations.txt had no usable lines; using built-ins.");
        }

        Log::Info("Loaded %d animation(s) from animations.txt.", static_cast<int>(g_list.size()));
    }

    const std::vector<AnimEntry>& List() { return g_list; }
    bool Empty() { return g_list.empty(); }
    bool Pending() { return g_pending.Active; }
    const char* Status() { return g_status; }

    void Play(int ped, int index)
    {
        if (ped == 0 || !ENTITY::DOES_ENTITY_EXIST(ped)) return;
        if (index < 0 || index >= static_cast<int>(g_list.size())) return;

        g_pending.Active = true;
        g_pending.Ped = ped;
        g_pending.Index = index;
        g_pending.StartedAt = GetTickCount();
        g_pending.LastRequest = 0;

        snprintf(g_status, sizeof(g_status), "Loading %s...", g_list[index].Label.c_str());
        Log::Info("Requested animation '%s' (%s/%s) for ped %d.",
            g_list[index].Label.c_str(), g_list[index].Dictionary.c_str(),
            g_list[index].Clip.c_str(), ped);
    }

    void Tick()
    {
        if (!g_pending.Active) return;

        DWORD now = GetTickCount();
        if (g_pending.Index < 0 || g_pending.Index >= static_cast<int>(g_list.size()))
        {
            g_pending.Active = false;
            return;
        }
        const AnimEntry& entry = g_list[g_pending.Index];

        if (!ENTITY::DOES_ENTITY_EXIST(g_pending.Ped))
        {
            STREAMING::REMOVE_ANIM_DICT(const_cast<char*>(entry.Dictionary.c_str()));
            g_pending.Active = false;
            return;
        }

        Hash dict = GAMEPLAY::GET_HASH_KEY(const_cast<char*>(entry.Dictionary.c_str()));

        if (STREAMING::HAS_ANIM_DICT_LOADED(const_cast<char*>(entry.Dictionary.c_str())))
        {
            AI::TASK_PLAY_ANIM(g_pending.Ped,
                const_cast<char*>(entry.Dictionary.c_str()),
                const_cast<char*>(entry.Clip.c_str()),
                8.0f, -8.0f, -1, 1, 0.0f, FALSE, FALSE, FALSE);
            STREAMING::REMOVE_ANIM_DICT(const_cast<char*>(entry.Dictionary.c_str()));

            snprintf(g_status, sizeof(g_status), "Playing %s", entry.Label.c_str());
            Log::Info("Playing animation '%s' on ped %d.", entry.Label.c_str(), g_pending.Ped);
            g_pending.Active = false;
            return;
        }

        if (now - g_pending.StartedAt > DictTimeout)
        {
            STREAMING::REMOVE_ANIM_DICT(const_cast<char*>(entry.Dictionary.c_str()));
            snprintf(g_status, sizeof(g_status), "Animation not found: %s", entry.Label.c_str());
            Log::Warn("Animation dictionary '%s' did not load (0x%08X).",
                entry.Dictionary.c_str(), static_cast<unsigned>(dict));
            g_pending.Active = false;
            return;
        }

        if (now - g_pending.LastRequest > 250)
        {
            STREAMING::REQUEST_ANIM_DICT(const_cast<char*>(entry.Dictionary.c_str()));
            g_pending.LastRequest = now;
        }
    }
}
