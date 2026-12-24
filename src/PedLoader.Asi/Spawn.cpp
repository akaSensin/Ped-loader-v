#include "Spawn.h"

#include <windows.h>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

#include "Log.h"
#include "PedIndex.h"
#include "Relations.h"
#include "SpawnedPeds.h"
#include "Voices.h"
#include "natives.h"
#include "types.h"

namespace
{
    struct PendingSpawn
    {
        bool Active = false;
        uint32_t Hash = 0;
        std::string Display;
        SpawnAction Action = SpawnAction::SpawnNpc;
        float Distance = 2.0f;
        bool Naked = false;
        CompanionRole Role = CompanionRole::None;
        std::string Voice;
        DWORD StartedAt = 0;
        DWORD LastRequest = 0;
    };

    PendingSpawn g_pending;

    int g_maxSpawned = 12;

    struct AutoSpawnState
    {
        bool Running = false;
        bool Done = false;
        size_t Index = 0;
        DWORD NextAt = 0;
    };

    AutoSpawnState g_auto;

    char g_status[320] = { 0 };
    bool g_statusError = false;
    DWORD g_statusUntil = 0;

    const DWORD LoadTimeout = 20000;

    // Models that already failed in this session. Retrying a broken model is what turns a
    // missing ped into a crash, so a failed model is remembered and refused.
    std::vector<uint32_t> g_failedModels;

    const int MaxFailedModels = 64;

    bool KnownBad(uint32_t hash)
    {
        for (uint32_t failed : g_failedModels)
        {
            if (failed == hash) return true;
        }
        return false;
    }

    void RememberBad(uint32_t hash)
    {
        if (KnownBad(hash)) return;
        if (static_cast<int>(g_failedModels.size()) >= MaxFailedModels) return;
        g_failedModels.push_back(hash);
    }

    void SetStatusInternal(const char* text, bool error)
    {
        strncpy_s(g_status, sizeof(g_status), text, _TRUNCATE);
        g_statusError = error;
        g_statusUntil = GetTickCount() + 5000;
    }

    /// Logs a failure with a stable code and a concrete next step, so "it did not spawn"
    /// in the game becomes something the log can explain.
    void Fail(const char* code, const std::string& display, uint32_t hash, const char* reason,
              const char* hint, const char* statusText)
    {
        SetStatusInternal(statusText, true);
        Log::Error("[%s] %s (0x%08X): %s", code, display.c_str(), hash, reason);
        if (hint != nullptr && hint[0] != '\0')
        {
            Log::Error("[%s] what to do: %s", code, hint);
        }
        RememberBad(hash);
    }

    /// Strips clothing components. Only meaningful for peds built from components
    /// (freemode style); single-mesh custom peds have nothing to remove.
    void ApplyNaked(Ped ped)
    {
        PED::CLEAR_ALL_PED_PROPS(ped);

        const int components[] = { 1, 3, 4, 5, 6, 8, 11 };
        for (int component : components)
        {
            PED::SET_PED_COMPONENT_VARIATION(ped, component, 0, 0, 0);
        }
    }

    Vector3 OffsetInFrontOfPlayer(float distance)
    {
        const Ped player = PLAYER::PLAYER_PED_ID();
        Vector3 coords = ENTITY::GET_ENTITY_COORDS(player, TRUE);
        float heading = ENTITY::GET_ENTITY_HEADING(player);
        float radians = heading * 3.14159265f / 180.0f;

        Vector3 result;
        result.x = coords.x - std::sin(radians) * distance;
        result.y = coords.y + std::cos(radians) * distance;
        result.z = coords.z;
        return result;
    }

    bool ExecuteSpawn()
    {
        const Ped player = PLAYER::PLAYER_PED_ID();
        if (player == 0)
        {
            SetStatusInternal("Player ped is not available yet.", true);
            return false;
        }

        if (g_pending.Action == SpawnAction::PlayAs)
        {
            PLAYER::SET_PLAYER_MODEL(PLAYER::PLAYER_ID(), static_cast<Hash>(g_pending.Hash));
            Ped newPlayer = PLAYER::PLAYER_PED_ID();
            if (newPlayer != 0 && ENTITY::DOES_ENTITY_EXIST(newPlayer))
            {
                PED::SET_PED_DEFAULT_COMPONENT_VARIATION(newPlayer);
            }

            char message[280];
            snprintf(message, sizeof(message), "%s %s (0x%08X).",
                Localize::Get(Str::NowPlaying).c_str(), g_pending.Display.c_str(), g_pending.Hash);
            SetStatusInternal(message, false);
            Log::Info("Set player model to %s (0x%08X).", g_pending.Display.c_str(), g_pending.Hash);
            return true;
        }

        // Refuse rather than fill the fixed ped pool. Exhausting it is a silent crash.
        if (SpawnedPeds::Count() >= g_maxSpawned)
        {
            Fail("PL-104", g_pending.Display, g_pending.Hash,
                "the spawn limit for this session was reached.",
                "Delete a spawned ped in the Spawned tab, or raise MaxSpawned in PedLoader.ini "
                "(1-40). Large numbers are risky because GTA V's ped pool is fixed.",
                Localize::Get(Str::SpawnLimit).c_str());
            return false;
        }

        Vector3 position = OffsetInFrontOfPlayer(g_pending.Distance);
        float heading = ENTITY::GET_ENTITY_HEADING(player);

        Ped ped = PED::CREATE_PED(4, static_cast<Hash>(g_pending.Hash),
            position.x, position.y, position.z, heading, TRUE, FALSE);

        if (ped == 0 || !ENTITY::DOES_ENTITY_EXIST(ped) || !ENTITY::IS_ENTITY_A_PED(ped))
        {
            // A half-created entity must not be left behind: it would be an orphan the game
            // keeps simulating, which is one of the ways a bad ped takes the session down.
            if (ped != 0 && ENTITY::DOES_ENTITY_EXIST(ped))
            {
                ENTITY::SET_ENTITY_AS_MISSION_ENTITY(ped, TRUE, TRUE);
                PED::DELETE_PED(&ped);
            }

            Fail("PL-103", g_pending.Display, g_pending.Hash,
                "CREATE_PED produced no usable ped entity.",
                "The ped's metadata or files are probably wrong. Check PedLoader.install.log, "
                "verify every .ydd/.ytd/.ymt belongs to this model, and raise GameConfig / "
                "Packfile Limit Adjuster if you have many peds installed.",
                Localize::Get(Str::SpawnUnsafe).c_str());
            return false;
        }

        ENTITY::SET_ENTITY_AS_MISSION_ENTITY(ped, TRUE, TRUE);

        if (!g_pending.Voice.empty())
        {
            Voices::Apply(ped, g_pending.Voice);
        }

        if (g_pending.Naked)
        {
            ApplyNaked(ped);
            Log::Info("Applied naked components to %s.", g_pending.Display.c_str());
        }

        if (g_pending.Role != CompanionRole::None)
        {
            Relations::AddFollower(ped, g_pending.Hash, g_pending.Display, g_pending.Role);
        }

        SpawnedPeds::Add(ped, g_pending.Hash, g_pending.Display, g_pending.Role != CompanionRole::None);

        char message[280];
        snprintf(message, sizeof(message), "%s %s.",
            Localize::Get(Str::Spawned).c_str(), g_pending.Display.c_str());
        SetStatusInternal(message, false);
        Log::Info("Spawned %s (0x%08X) at %.2f %.2f %.2f.", g_pending.Display.c_str(),
            g_pending.Hash, position.x, position.y, position.z);
        return true;
    }
}

namespace Spawn
{
    void Request(uint32_t hash, const std::string& display, SpawnAction action, float distance,
                 bool naked, CompanionRole role, const std::string& voice)
    {
        if (hash == 0)
        {
            SetStatusInternal("Invalid model hash.", true);
            return;
        }

        // A model that already failed would fail the same way; retrying it is how a bad ped
        // becomes a crash instead of an error message.
        if (KnownBad(hash))
        {
            char message[280];
            snprintf(message, sizeof(message), "%s: %s (see PedLoader.log)",
                Localize::Get(Str::SpawnBlocked).c_str(), display.c_str());
            SetStatusInternal(message, true);
            Log::Warn("Refused %s (0x%08X): it already failed this session (see the earlier PL- code).",
                display.c_str(), hash);
            return;
        }

        bool valid = STREAMING::IS_MODEL_VALID(static_cast<Hash>(hash)) != 0;
        bool inCdImage = STREAMING::IS_MODEL_IN_CDIMAGE(static_cast<Hash>(hash)) != 0;

        Log::Info("Requesting %s (0x%08X), action %s, naked %s, role %d, voice '%s', valid %s, inCdImage %s.",
            display.c_str(), hash,
            action == SpawnAction::PlayAs ? "play-as" : "spawn",
            naked ? "yes" : "no", static_cast<int>(role), voice.c_str(),
            valid ? "yes" : "no", inCdImage ? "yes" : "no");

        // The game does not know this model at all: waiting 20 s for it would only end in a
        // timeout, so fail immediately with the reason.
        if (!valid || !inCdImage)
        {
            Fail("PL-101", display, hash,
                "the game does not have this model registered.",
                "Rebuild with PedLoader.Install.exe, make sure dlclist.xml contains "
                "dlcpacks:/pedloader/, and restart GTA V. If other peds work and only this one "
                "does not, its .yft/.ymt is probably corrupt or named differently.",
                Localize::Get(Str::ModelMissing).c_str());
            return;
        }

        g_pending.Active = true;
        g_pending.Hash = hash;
        g_pending.Display = display;
        g_pending.Action = action;
        g_pending.Distance = distance;
        g_pending.Naked = naked;
        g_pending.Role = role;
        g_pending.Voice = voice;
        g_pending.StartedAt = GetTickCount();
        g_pending.LastRequest = 0;

        SetStatusInternal(Localize::Get(Str::Loading).c_str(), false);
    }

    void Tick()
    {
        if (!g_pending.Active) return;

        DWORD now = GetTickCount();

        if (STREAMING::HAS_MODEL_LOADED(static_cast<Hash>(g_pending.Hash)))
        {
            ExecuteSpawn();
            STREAMING::SET_MODEL_AS_NO_LONGER_NEEDED(static_cast<Hash>(g_pending.Hash));
            g_pending.Active = false;
            return;
        }

        if (now - g_pending.StartedAt > LoadTimeout)
        {
            Fail("PL-102", g_pending.Display, g_pending.Hash,
                "the model never finished streaming (20 s timeout).",
                "The pack is installed but the model was not found. Verify the pack with "
                "PedLoader.Install.exe --status, close other programs that edit update.rpf, and "
                "raise GameConfig / Packfile Limit Adjuster / HeapAdjuster if your install is "
                "already large.",
                Localize::Get(Str::Timeout).c_str());
            STREAMING::SET_MODEL_AS_NO_LONGER_NEEDED(static_cast<Hash>(g_pending.Hash));
            g_pending.Active = false;
            return;
        }

        if (now - g_pending.LastRequest > 500)
        {
            STREAMING::REQUEST_MODEL(static_cast<Hash>(g_pending.Hash));
            g_pending.LastRequest = now;
        }
    }

    void TickAutoSpawn(const PedLoaderConfig& config)
    {
        if (g_auto.Done) return;

        if (config.AutoSpawn.empty())
        {
            g_auto.Done = true;
            return;
        }

        if (!g_auto.Running)
        {
            g_auto.Running = true;
            g_auto.Index = 0;
            g_auto.NextAt = 0;
            Log::Info("Auto-spawn list has %d ped(s).", static_cast<int>(config.AutoSpawn.size()));
        }

        // Wait until the player actually exists and the world is ready.
        if (!PLAYER::IS_PLAYER_PLAYING(PLAYER::PLAYER_ID())) return;
        if (PLAYER::PLAYER_PED_ID() == 0) return;

        DWORD now = GetTickCount();
        if (g_auto.NextAt != 0 && static_cast<int>(now - g_auto.NextAt) < 0) return;
        if (g_pending.Active) return;

        if (g_auto.Index >= config.AutoSpawn.size())
        {
            g_auto.Done = true;
            Log::Info("Auto-spawn finished.");
            return;
        }

        const std::string& model = config.AutoSpawn[g_auto.Index];
        g_auto.Index++;

        uint32_t hash = PedIndex::Joaat(model);
        std::string display = model;
        for (const auto& entry : PedIndex::Entries())
        {
            if (entry.Hash == hash) { display = entry.Display; break; }
        }

        Log::Info("Auto-spawning %s.", display.c_str());
        Request(hash, display, SpawnAction::SpawnNpc, config.SpawnDistance,
            config.AutoSpawnNaked, config.AutoSpawnRole);

        // Give each ped time to stream in before the next one.
        g_auto.NextAt = now + 2500;
    }

    void SetStatus(const char* text, bool error) { SetStatusInternal(text, error); }
    const char* StatusText() { return g_status; }
    bool StatusIsError() { return g_statusError; }
    bool StatusVisible() { return g_status[0] != 0 && GetTickCount() < g_statusUntil; }
    bool Busy() { return g_pending.Active; }

    void SetLimits(int maxSpawned)
    {
        g_maxSpawned = maxSpawned < 1 ? 1 : (maxSpawned > 40 ? 40 : maxSpawned);
        Log::Info("Spawn limit is %d ped(s).", g_maxSpawned);
    }

    bool IsKnownBad(uint32_t hash) { return KnownBad(hash); }
}
