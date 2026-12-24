#include "Menu.h"

#include <windows.h>
#include <shellapi.h>
#include <algorithm>
#pragma comment(lib, "shell32.lib")
#include <cctype>
#include <cstdio>
#include <string>
#include <vector>

#include "Animations.h"
#include "CamFocus.h"
#include "IniFile.h"
#include "Localization.h"
#include "PedActions.h"
#include "PedIndex.h"
#include "Relations.h"
#include "Spawn.h"
#include "SpawnedPeds.h"
#include "TextDraw.h"
#include "Version.h"
#include "Voices.h"
#include "keyboard.h"
#include "natives.h"

namespace
{
    enum class View
    {
        List,
        Actions,
        Spawned,
        SpawnedActions,
        Animation,
        Voice,
        Settings,
        Colour,
        Update
    };

    const int MaxRows = 11;
    const int MinPanelRows = 5;
    const int TabCount = 4;

    // Compact Menyoo-2-inspired proportions (slightly roomier width & row height).
    const float PanelX = 0.016f;
    const float PanelY = 0.024f;
    const float PanelW = 0.258f;
    const float PadX = 0.011f;
    const float InnerW = PanelW - PadX * 2.0f;
    const float HeaderH = 0.074f;
    const float SubBarH = 0.030f;
    const float RowH = 0.0345f;
    const float SearchH = 0.0280f;
    const float FooterLineH = 0.0240f;
    const float ListTopPad = 0.004f;
    const float ListBottomPad = 0.004f;
    const int BackgroundAlpha = 238;
    const int SelectionTintAlpha = 58;

    // Arrow repeat with acceleration while the key is held.
    const DWORD NavInitialDelay = 400;
    const DWORD NavRepeatStart = 130;
    const DWORD NavRepeatMin = 45;
    const DWORD NavAccelAfter = 900;      // ms held before speeding up

    bool g_open = false;
    View g_view = View::List;
    int g_tab = 0;

    int g_selected = 0;
    int g_scroll = 0;
    int g_actionSelected = 0;

    int g_spawnedSelected = 0;
    int g_spawnedScroll = 0;

    int g_animSelected = 0;
    int g_animScroll = 0;

    int g_settingsSelected = 0;
    int g_updateSelected = 0;
    int g_colour = 0;
    int g_channel = 0;

    std::string g_filter;
    std::vector<size_t> g_filtered;
    size_t g_lastEntryCount = 0;

    COLORREF g_accent = RGB(255, 255, 255);
    COLORREF g_text = RGB(255, 255, 255);
    COLORREF g_editAccent = RGB(255, 255, 255);
    COLORREF g_editText = RGB(255, 255, 255);
    COLORREF g_editBackground = RGB(0, 0, 0);
    COLORREF g_background = RGB(0, 0, 0);
    bool g_editInvincible = false;
    int g_voiceSelected = 0;
    int g_voiceScroll = 0;

    const float g_zoomSteps[] = { 0.6f, 0.8f, 1.0f, 1.3f, 1.6f, 2.0f };
    const int g_zoomCount = static_cast<int>(sizeof(g_zoomSteps) / sizeof(g_zoomSteps[0]));

    struct NavState
    {
        DWORD FirstAt = 0;
        DWORD LastRepeat = 0;
        bool Held = false;
    };

    NavState g_navUp;
    NavState g_navDown;
    NavState g_navLeft;
    NavState g_navRight;

    std::string Lower(std::string text)
    {
        std::transform(text.begin(), text.end(), text.begin(),
            [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
        return text;
    }

    std::string Clip(const std::string& text, size_t max)
    {
        if (text.size() <= max) return text;
        if (max <= 3) return text.substr(0, max);
        return text.substr(0, max - 3) + "...";
    }

    void Get(int colour, int& r, int& g, int& b)
    {
        r = GetRValue(colour);
        g = GetGValue(colour);
        b = GetBValue(colour);
    }

    void SetChannel(COLORREF& colour, int channel, int value)
    {
        int r, g, b;
        Get(colour, r, g, b);
        value = std::max(0, std::min(255, value));

        if (channel == 0) r = value;
        else if (channel == 1) g = value;
        else b = value;

        colour = RGB(r, g, b);
    }

    int GetChannel(COLORREF colour, int channel)
    {
        if (channel == 0) return GetRValue(colour);
        if (channel == 1) return GetGValue(colour);
        return GetBValue(colour);
    }

    /// One press, a pause, then a repeat that keeps getting faster while held.
    bool NavPressed(DWORD key, NavState& state)
    {
        DWORD now = GetTickCount();

        if (!IsKeyDown(key))
        {
            state.Held = false;
            return IsKeyJustUp(key);
        }

        if (!state.Held)
        {
            if (!IsKeyJustUp(key)) return false;
            state.Held = true;
            state.FirstAt = now;
            state.LastRepeat = now;
            return true;
        }

        DWORD held = now - state.FirstAt;
        if (held < NavInitialDelay) return false;

        // Speed ramps up the longer the key is held, down to NavRepeatMin.
        DWORD repeat = NavRepeatStart;
        if (held > NavAccelAfter)
        {
            DWORD extra = held - NavAccelAfter;
            DWORD reduction = extra / 4;
            if (reduction > NavRepeatStart - NavRepeatMin) reduction = NavRepeatStart - NavRepeatMin;
            repeat = NavRepeatStart - reduction;
        }

        if (now - state.LastRepeat < repeat) return false;

        state.LastRepeat = now;
        return true;
    }

    bool NavUp() { return NavPressed(VK_UP, g_navUp) || NavPressed(VK_NUMPAD8, g_navUp); }
    bool NavDown() { return NavPressed(VK_DOWN, g_navDown) || NavPressed(VK_NUMPAD2, g_navDown); }
    bool NavLeft() { return NavPressed(VK_LEFT, g_navLeft) || NavPressed(VK_NUMPAD4, g_navLeft); }
    bool NavRight() { return NavPressed(VK_RIGHT, g_navRight) || NavPressed(VK_NUMPAD6, g_navRight); }

    bool EnterPressed() { return IsKeyJustUp(VK_RETURN) || IsKeyJustUp(VK_NUMPAD5); }

    bool Matches(const PedEntry& entry, const std::string& lowerFilter)
    {
        if (lowerFilter.empty()) return true;
        return Lower(entry.Display).find(lowerFilter) != std::string::npos ||
               Lower(entry.Model).find(lowerFilter) != std::string::npos;
    }

    void RebuildFilter(bool resetSelection)
    {
        const auto& all = PedIndex::Entries();
        g_filtered.clear();

        std::string lowerFilter = Lower(g_filter);
        for (size_t i = 0; i < all.size(); i++)
        {
            if (Matches(all[i], lowerFilter)) g_filtered.push_back(i);
        }

        if (resetSelection)
        {
            g_selected = 0;
            g_scroll = 0;
        }

        if (g_selected >= static_cast<int>(g_filtered.size())) g_selected = static_cast<int>(g_filtered.size()) - 1;
        if (g_selected < 0) g_selected = 0;
    }

    void Move(int& selected, int& scroll, int count, int delta)
    {
        if (count <= 0) return;

        selected += delta;
        if (selected < 0) selected = 0;
        if (selected >= count) selected = count - 1;

        if (selected < scroll) scroll = selected;
        if (selected >= scroll + MaxRows) scroll = selected - MaxRows + 1;
    }

    const PedEntry* SelectedEntry()
    {
        if (g_filtered.empty() || g_selected < 0 || g_selected >= static_cast<int>(g_filtered.size()))
            return nullptr;
        int index = static_cast<int>(g_filtered[g_selected]);
        const auto& all = PedIndex::Entries();
        if (index < 0 || index >= static_cast<int>(all.size())) return nullptr;
        return &all[index];
    }

    std::vector<Str> BuildPedActions()
    {
        return {
            Str::Spawn, Str::PlayAs, Str::SpawnAtStart, Str::Back
        };
    }

    /// Index of the "spawn at startup" toggle inside BuildPedActions().
    const int ActionSpawnAtStart = 2;

    bool IsAutoSpawnModel(const std::string& model, const PedLoaderConfig& config)
    {
        for (const auto& entry : config.AutoSpawn)
        {
            if (entry.size() == model.size() &&
                std::equal(entry.begin(), entry.end(), model.begin(), [](char a, char b)
                {
                    return std::tolower(static_cast<unsigned char>(a)) ==
                        std::tolower(static_cast<unsigned char>(b));
                }))
            {
                return true;
            }
        }
        return false;
    }

    /// Action labels that depend on the selected ped's live state.
    std::vector<std::string> BuildSpawnedActionLabels()
    {
        int ped = 0;
        const auto& peds = SpawnedPeds::All();
        if (g_spawnedSelected >= 0 && g_spawnedSelected < static_cast<int>(peds.size()))
        {
            ped = peds[g_spawnedSelected].Ped;
        }

        bool invincible = SpawnedPeds::IsInvincible(ped);
        const Companion* comp = Relations::Find(ped);
        bool isFollower = comp != nullptr && comp->Role == CompanionRole::Follower;
        bool isGuard = comp != nullptr && comp->Role == CompanionRole::Guard;

        std::string invincibleLabel = std::string(Localize::Get(Str::Invincible)) + ": " +
            (invincible ? Localize::Get(Str::On) : Localize::Get(Str::Off));
        std::string followerLabel = isFollower ? Localize::Get(Str::Dismiss) : Localize::Get(Str::Follower);
        std::string guardLabel = isGuard ? Localize::Get(Str::Dismiss) : Localize::Get(Str::Guard);

        return {
            Localize::Get(Str::LookAt),
            invincibleLabel,
            Localize::Get(Str::RemoveClothes),
            followerLabel,
            guardLabel,
            Localize::Get(Str::GiveWeapons),
            Localize::Get(Str::SetVoice),
            Localize::Get(Str::PlayAnimation),
            Localize::Get(Str::DeletePed),
            Localize::Get(Str::DeleteAll),
            Localize::Get(Str::Back)
        };
    }

    void DrawRect(float x, float y, float w, float h, int r, int g, int b, int a)
    {
        GRAPHICS::DRAW_RECT(x + w * 0.5f, y + h * 0.5f, w, h, r, g, b, a);
    }

    void DrawText(const std::string& text, float x, float y, float scale, int r, int g, int b, int a,
                  int align = GtaUniText::AlignLeft, float maxWidth = 0.0f, bool bold = false)
    {
        TextDraw::Draw(text, x, y, scale, r, g, b, a, align, maxWidth, bold);
    }

    int ClampChannel(int value)
    {
        return value < 0 ? 0 : (value > 255 ? 255 : value);
    }

    void DrawChrome(const std::string& subtitle, const std::string& badge, float panelHeight, bool showTabs)
    {
        int br = GetRValue(g_background);
        int bg = GetGValue(g_background);
        int bb = GetBValue(g_background);

        // Soft outer panel with crisp 1px border and subtly layered header / subbar.
        DrawRect(PanelX, PanelY, PanelW, panelHeight, br, bg, bb, BackgroundAlpha);

        int headR = ClampChannel(br + 10);
        int headG = ClampChannel(bg + 10);
        int headB = ClampChannel(bb + 12);
        DrawRect(PanelX, PanelY, PanelW, HeaderH, headR, headG, headB, 250);

        int subR = ClampChannel(br + 18);
        int subG = ClampChannel(bg + 18);
        int subB = ClampChannel(bb + 20);
        float subY = PanelY + HeaderH;
        DrawRect(PanelX, subY, PanelW, SubBarH, subR, subG, subB, 250);

        int edgeR = ClampChannel(br + 36);
        int edgeG = ClampChannel(bg + 36);
        int edgeB = ClampChannel(bb + 40);
        const float borderX = 0.0009f;
        const float borderY = 0.0014f;

        DrawRect(PanelX, PanelY, PanelW, borderY, edgeR, edgeG, edgeB, 255);
        DrawRect(PanelX, PanelY + panelHeight - borderY, PanelW, borderY, edgeR, edgeG, edgeB, 255);
        DrawRect(PanelX, PanelY, borderX, panelHeight, edgeR, edgeG, edgeB, 255);
        DrawRect(PanelX + PanelW - borderX, PanelY, borderX, panelHeight, edgeR, edgeG, edgeB, 255);
        DrawRect(PanelX, subY + SubBarH - borderY, PanelW, borderY, edgeR, edgeG, edgeB, 255);

        int ar, ag, ab, tr, tg, tb;
        Get(g_accent, ar, ag, ab);
        Get(g_text, tr, tg, tb);

        // Crisp accent rule separating header and tab/breadcrumb bar.
        DrawRect(PanelX, subY - 0.0018f, PanelW, 0.0018f, ar, ag, ab, 235);

        DrawText("PED LOADER V", PanelX + PadX, PanelY + 0.0080f, 0.39f, tr, tg, tb, 255,
            GtaUniText::AlignLeft, InnerW - 0.048f, true);
        DrawText("made by sensin", PanelX + PadX, PanelY + 0.0365f, 0.178f, ar, ag, ab, 215,
            GtaUniText::AlignLeft, InnerW - 0.048f);
        DrawText("itsensin on nexus mods", PanelX + PadX, PanelY + 0.0525f, 0.162f, tr, tg, tb, 150,
            GtaUniText::AlignLeft, InnerW - 0.012f);
        DrawText("v" PEDLOADER_VERSION, PanelX + PanelW - PadX, PanelY + 0.0110f, 0.170f, tr, tg, tb, 130,
            GtaUniText::AlignRight, 0.044f);

        if (showTabs)
        {
            Str tabKeys[TabCount] = { Str::TabPeds, Str::TabSpawned, Str::TabSettings, Str::TabUpdate };
            float tabW = PanelW / static_cast<float>(TabCount);

            for (int i = 0; i < TabCount; i++)
            {
                const std::string& label = Localize::Get(tabKeys[i]);
                bool active = i == g_tab;
                float centerX = PanelX + tabW * (static_cast<float>(i) + 0.5f);

                DrawText(label, centerX, subY + 0.0062f, 0.198f,
                    active ? ar : tr, active ? ag : tg, active ? ab : tb, active ? 255 : 140,
                    GtaUniText::AlignCenter, tabW - 0.008f, active);

                if (active)
                {
                    DrawRect(PanelX + tabW * static_cast<float>(i) + 0.005f, subY + SubBarH - 0.0022f,
                        tabW - 0.010f, 0.0022f, ar, ag, ab, 255);
                }
            }
        }
        else
        {
            float badgeReserve = badge.empty() ? 0.0f : 0.042f;
            if (!subtitle.empty())
            {
                DrawText(subtitle, PanelX + PadX, subY + 0.0055f, 0.195f, tr, tg, tb, 235,
                    GtaUniText::AlignLeft, InnerW - badgeReserve, true);
            }
            if (!badge.empty())
            {
                DrawText(badge, PanelX + PanelW - PadX, subY + 0.0060f, 0.180f, ar, ag, ab, 220,
                    GtaUniText::AlignRight, 0.038f);
            }
        }
    }

    void DrawScrollbar(float listTop, int visibleRows, int totalCount, int scroll)
    {
        if (totalCount <= visibleRows || visibleRows <= 0) return;

        float trackH = visibleRows * RowH - 0.004f;
        float trackX = PanelX + PanelW - 0.0040f;
        float trackY = listTop + 0.002f;

        int tr, tg, tb, ar, ag, ab;
        Get(g_text, tr, tg, tb);
        Get(g_accent, ar, ag, ab);

        DrawRect(trackX, trackY, 0.0020f, trackH, tr, tg, tb, 35);

        float thumbFrac = static_cast<float>(visibleRows) / static_cast<float>(totalCount);
        float thumbH = std::max(0.016f, trackH * thumbFrac);
        float maxScroll = static_cast<float>(totalCount - visibleRows);
        float posFrac = maxScroll > 0.0f ? static_cast<float>(scroll) / maxScroll : 0.0f;
        float thumbY = trackY + (trackH - thumbH) * posFrac;

        DrawRect(trackX, thumbY, 0.0020f, thumbH, ar, ag, ab, 200);
    }

    std::wstring PreviewFolder()
    {
        static std::wstring folder;
        if (!folder.empty()) return folder;

        wchar_t exePath[MAX_PATH] = { 0 };
        DWORD len = GetModuleFileNameW(nullptr, exePath, MAX_PATH);
        if (len == 0) return folder;

        std::wstring dir(exePath, len);
        size_t slash = dir.find_last_of(L"\\/");
        if (slash != std::wstring::npos) dir.resize(slash);
        folder = dir + L"\\PedLoader\\previews\\";
        return folder;
    }

    std::string g_previewCacheModel;
    std::wstring g_previewCachePath;
    DWORD g_previewCacheAt = 0;

    std::wstring FindPreviewImage(const std::string& model)
    {
        if (model.empty()) return std::wstring();

        DWORD now = GetTickCount();
        if (model == g_previewCacheModel && static_cast<int>(now - g_previewCacheAt) < 2000)
        {
            return g_previewCachePath;
        }

        const std::wstring base = PreviewFolder() + std::wstring(model.begin(), model.end());
        const wchar_t* exts[] = { L".png", L".jpg", L".jpeg", L".webp" };
        std::wstring found;
        for (const wchar_t* ext : exts)
        {
            std::wstring candidate = base + ext;
            DWORD attrs = GetFileAttributesW(candidate.c_str());
            if (attrs != INVALID_FILE_ATTRIBUTES && !(attrs & FILE_ATTRIBUTE_DIRECTORY))
            {
                found = candidate;
                break;
            }
        }

        g_previewCacheModel = model;
        g_previewCachePath = found;
        g_previewCacheAt = now;
        return found;
    }

    void DrawPreviewCard(const std::string& model, const std::string& title)
    {
        std::wstring path = FindPreviewImage(model);
        if (path.empty()) return;

        const float cardX = PanelX + PanelW + 0.008f;
        const float cardY = PanelY;
        const float cardW = 0.142f;
        const float captionH = 0.026f;
        const float imgPad = 0.004f;
        const float imgH = 0.215f;
        const float cardH = imgPad * 2.0f + imgH + captionH;

        int br = GetRValue(g_background);
        int bg = GetGValue(g_background);
        int bb = GetBValue(g_background);
        int edgeR = ClampChannel(br + 36);
        int edgeG = ClampChannel(bg + 36);
        int edgeB = ClampChannel(bb + 40);
        int tr, tg, tb;
        Get(g_text, tr, tg, tb);

        DrawRect(cardX, cardY, cardW, cardH, br, bg, bb, BackgroundAlpha);
        const float bx = 0.0009f, by = 0.0014f;
        DrawRect(cardX, cardY, cardW, by, edgeR, edgeG, edgeB, 255);
        DrawRect(cardX, cardY + cardH - by, cardW, by, edgeR, edgeG, edgeB, 255);
        DrawRect(cardX, cardY, bx, cardH, edgeR, edgeG, edgeB, 255);
        DrawRect(cardX + cardW - bx, cardY, bx, cardH, edgeR, edgeG, edgeB, 255);
        DrawRect(cardX, cardY + imgPad * 2.0f + imgH, cardW, by, edgeR, edgeG, edgeB, 255);

        GtaUniText::AddImage(path, cardX + imgPad, cardY + imgPad, cardW - imgPad * 2.0f, imgH, 255);
        DrawText(title, cardX + cardW * 0.5f, cardY + imgPad * 2.0f + imgH + 0.0050f, 0.190f,
            tr, tg, tb, 235, GtaUniText::AlignCenter, cardW - 0.012f);
    }

    void DrawHints(const std::vector<Str>& ids, float panelTop, float panelHeight)
    {
        if (ids.empty()) return;

        int br = GetRValue(g_background);
        int bg = GetGValue(g_background);
        int bb = GetBValue(g_background);
        int footR = ClampChannel(br + 10);
        int footG = ClampChannel(bg + 10);
        int footB = ClampChannel(bb + 12);
        int edgeR = ClampChannel(br + 36);
        int edgeG = ClampChannel(bg + 36);
        int edgeB = ClampChannel(bb + 40);

        float footH = static_cast<float>(ids.size()) * FooterLineH + 0.003f;
        float footY = panelTop + panelHeight - footH;
        DrawRect(PanelX + 0.0009f, footY, PanelW - 0.0018f, footH - 0.0014f, footR, footG, footB, 245);
        DrawRect(PanelX, footY, PanelW, 0.0012f, edgeR, edgeG, edgeB, 255);

        int tr, tg, tb;
        Get(g_text, tr, tg, tb);

        float y = footY + 0.0042f;
        for (auto id : ids)
        {
            const std::string& line = Localize::Get(id);
            if (line.empty()) continue;
            DrawText(line, PanelX + PadX, y, 0.165f, tr, tg, tb, 145,
                GtaUniText::AlignLeft, InnerW);
            y += FooterLineH;
        }
    }

    void DrawRowHighlight(float rowY, bool selected)
    {
        if (!selected) return;

        int ar, ag, ab;
        Get(g_accent, ar, ag, ab);

        DrawRect(PanelX + 0.002f, rowY + 0.0010f, PanelW - 0.004f, RowH - 0.0020f,
            ar, ag, ab, SelectionTintAlpha);
        DrawRect(PanelX + 0.002f, rowY + 0.0010f, 0.0022f, RowH - 0.0020f, ar, ag, ab, 255);
    }

    void DrawMenuItem(const std::string& label, float rowY, bool selected, bool enabled, bool hasSubmenu = false)
    {
        int ar, ag, ab, tr, tg, tb;
        Get(g_accent, ar, ag, ab);
        Get(g_text, tr, tg, tb);

        DrawRowHighlight(rowY, selected);

        int r = enabled ? (selected ? ar : tr) : 110;
        int g = enabled ? (selected ? ag : tg) : 110;
        int b = enabled ? (selected ? ab : tb) : 110;

        float rightReserve = hasSubmenu ? 0.014f : 0.0f;
        DrawText(label, PanelX + PadX, rowY + 0.0066f, 0.230f, r, g, b, 255,
            GtaUniText::AlignLeft, InnerW - rightReserve);

        if (hasSubmenu)
        {
            DrawText(">", PanelX + PanelW - PadX, rowY + 0.0066f, 0.220f, r, g, b, 180,
                GtaUniText::AlignRight, 0.012f);
        }
    }

    void DrawValue(const std::string& value, float rowY, float maxW = 0.082f)
    {
        int ar, ag, ab;
        Get(g_accent, ar, ag, ab);
        DrawText(value, PanelX + PanelW - PadX, rowY + 0.0074f, 0.205f, ar, ag, ab, 235,
            GtaUniText::AlignRight, maxW);
    }

    void DrawPedRow(const PedEntry& entry, bool selected, float rowY, bool hasScrollbar)
    {
        int ar, ag, ab, tr, tg, tb;
        Get(g_accent, ar, ag, ab);
        Get(g_text, tr, tg, tb);

        DrawRowHighlight(rowY, selected);

        float rightPad = hasScrollbar ? 0.013f : PadX;
        float rightEdge = PanelX + PanelW - rightPad;
        const float tagMaxW = 0.066f;
        const float nameMaxW = (rightEdge - (PanelX + PadX)) - tagMaxW - 0.006f;

        DrawText(entry.Display, PanelX + PadX, rowY + 0.0066f, 0.232f,
            selected ? ar : tr, selected ? ag : tg, selected ? ab : tb, 255,
            GtaUniText::AlignLeft, nameMaxW);

        bool blocked = Spawn::IsKnownBad(entry.Hash);
        if (blocked)
        {
            DrawText(Localize::Get(Str::SpawnBlocked), rightEdge, rowY + 0.0084f, 0.172f,
                224, 104, 96, 230, GtaUniText::AlignRight, tagMaxW);
            return;
        }

        std::string tag = entry.Model;
        bool isCompanion = false;
        for (const auto& companion : Relations::All())
        {
            if (companion.Model != entry.Hash) continue;
            tag = companion.Role == CompanionRole::Guard
                ? std::string(Localize::Get(Str::TagGuard))
                : std::string(Localize::Get(Str::TagFollower));
            isCompanion = true;
            break;
        }

        DrawText(tag, rightEdge, rowY + 0.0084f, 0.175f,
            isCompanion ? ar : tr, isCompanion ? ag : tg, isCompanion ? ab : tb,
            isCompanion ? 230 : 125, GtaUniText::AlignRight, tagMaxW);
    }

    float DistanceTo(int ped)
    {
        if (ped == 0 || !ENTITY::DOES_ENTITY_EXIST(ped)) return -1.0f;
        if (!PLAYER::IS_PLAYER_PLAYING(PLAYER::PLAYER_ID())) return -1.0f;

        Vector3 a = ENTITY::GET_ENTITY_COORDS(PLAYER::PLAYER_PED_ID(), FALSE);
        Vector3 b = ENTITY::GET_ENTITY_COORDS(ped, FALSE);
        return GAMEPLAY::GET_DISTANCE_BETWEEN_COORDS(a.x, a.y, a.z, b.x, b.y, b.z, TRUE);
    }

    void DrawList()
    {
        const auto& all = PedIndex::Entries();
        int totalFiltered = static_cast<int>(g_filtered.size());
        int visibleRows = std::min<int>(MaxRows, totalFiltered);
        int rowsForHeight = std::max(MinPanelRows, visibleRows);
        bool hasScrollbar = totalFiltered > MaxRows;

        float footH = FooterLineH + 0.003f;
        float panelH = HeaderH + SubBarH + ListTopPad + rowsForHeight * RowH + ListBottomPad + SearchH + footH;

        DrawChrome(std::string(), std::string(), panelH, true);
        float listTop = PanelY + HeaderH + SubBarH + ListTopPad;

        if (all.empty())
        {
            DrawText(Localize::Get(Str::NoPeds), PanelX + PadX, listTop + 0.010f, 0.210f, 224, 112, 104, 255,
                GtaUniText::AlignLeft, InnerW);
        }
        else if (g_filtered.empty())
        {
            int tr, tg, tb;
            Get(g_text, tr, tg, tb);
            DrawText(Localize::Get(Str::NoMatch), PanelX + PadX, listTop + 0.010f, 0.210f, tr, tg, tb, 160,
                GtaUniText::AlignLeft, InnerW);
        }
        else
        {
            for (int row = 0; row < visibleRows; row++)
            {
                int index = g_scroll + row;
                if (index >= totalFiltered) break;
                DrawPedRow(PedIndex::Entries()[g_filtered[index]], index == g_selected, listTop + row * RowH, hasScrollbar);
            }
            DrawScrollbar(listTop, visibleRows, totalFiltered, g_scroll);
        }

        int ar, ag, ab, tr, tg, tb, br, bg, bb;
        Get(g_accent, ar, ag, ab);
        Get(g_text, tr, tg, tb);
        Get(g_background, br, bg, bb);

        float searchY = listTop + rowsForHeight * RowH + ListBottomPad;
        int sR = ClampChannel(br + 14), sG = ClampChannel(bg + 14), sB = ClampChannel(bb + 16);
        int edgeR = ClampChannel(br + 36), edgeG = ClampChannel(bg + 36), edgeB = ClampChannel(bb + 40);
        DrawRect(PanelX + 0.0009f, searchY, PanelW - 0.0018f, SearchH, sR, sG, sB, 245);
        DrawRect(PanelX, searchY, PanelW, 0.0012f, edgeR, edgeG, edgeB, 255);

        char count[32];
        if (g_filtered.empty()) snprintf(count, sizeof(count), "0/%d", static_cast<int>(all.size()));
        else snprintf(count, sizeof(count), "%d/%d", g_selected + 1, totalFiltered);

        std::string filterLine = std::string(Localize::Get(Str::Search)) + ": " +
            (g_filter.empty() ? std::string(Localize::Get(Str::SearchHint)) : g_filter + "_");
        DrawText(filterLine, PanelX + PadX, searchY + 0.0055f, 0.190f,
            g_filter.empty() ? tr : ar, g_filter.empty() ? tg : ag, g_filter.empty() ? tb : ab,
            g_filter.empty() ? 130 : 255, GtaUniText::AlignLeft, InnerW - 0.042f);
        DrawText(count, PanelX + PanelW - PadX, searchY + 0.0058f, 0.180f, ar, ag, ab, 210,
            GtaUniText::AlignRight, 0.038f);

        DrawHints({ Str::HintMain }, PanelY, panelH);

        const PedEntry* current = SelectedEntry();
        if (current != nullptr)
        {
            DrawPreviewCard(current->Model, current->Display);
        }
    }

    void DrawActionList(const std::vector<std::string>& labels, const std::string& subtitle,
                        std::vector<Str> hints, const std::vector<int>& submenuIndices = {})
    {
        int rows = static_cast<int>(labels.size());
        float footH = hints.empty() ? 0.0f : static_cast<float>(hints.size()) * FooterLineH + 0.003f;
        float panelH = HeaderH + SubBarH + ListTopPad + rows * RowH + ListBottomPad + footH;

        char badge[24];
        snprintf(badge, sizeof(badge), "%d/%d", rows > 0 ? g_actionSelected + 1 : 0, rows);
        DrawChrome(subtitle, badge, panelH, false);

        float listTop = PanelY + HeaderH + SubBarH + ListTopPad;
        for (int i = 0; i < rows; i++)
        {
            bool sub = std::find(submenuIndices.begin(), submenuIndices.end(), i) != submenuIndices.end();
            DrawMenuItem(labels[i], listTop + i * RowH, i == g_actionSelected, true, sub);
        }

        DrawHints(hints, PanelY, panelH);
    }

    void DrawSpawned()
    {
        const auto& peds = SpawnedPeds::All();
        int total = static_cast<int>(peds.size());
        int visibleRows = std::min<int>(MaxRows, total);
        int rowsForHeight = std::max(MinPanelRows, visibleRows);
        bool hasScrollbar = total > MaxRows;

        float footH = FooterLineH + 0.003f;
        float panelH = HeaderH + SubBarH + ListTopPad + rowsForHeight * RowH + ListBottomPad + footH;

        DrawChrome(std::string(), std::string(), panelH, true);

        float listTop = PanelY + HeaderH + SubBarH + ListTopPad;
        int tr, tg, tb, ar, ag, ab;
        Get(g_text, tr, tg, tb);
        Get(g_accent, ar, ag, ab);

        if (peds.empty())
        {
            DrawText(Localize::Get(Str::NoSpawned), PanelX + PadX, listTop + 0.010f, 0.210f, tr, tg, tb, 160,
                GtaUniText::AlignLeft, InnerW);
        }
        else
        {
            if (g_spawnedSelected >= total) g_spawnedSelected = total - 1;
            if (g_spawnedSelected < 0) g_spawnedSelected = 0;
            int maxScroll = std::max(0, total - MaxRows);
            if (g_spawnedScroll > maxScroll) g_spawnedScroll = maxScroll;
            if (g_spawnedScroll < 0) g_spawnedScroll = 0;
            float rightPad = hasScrollbar ? 0.013f : PadX;
            float rightEdge = PanelX + PanelW - rightPad;

            for (int row = 0; row < visibleRows; row++)
            {
                int index = g_spawnedScroll + row;
                if (index >= total) break;

                const auto& ped = peds[index];
                bool selected = index == g_spawnedSelected;
                float rowY = listTop + row * RowH;

                DrawRowHighlight(rowY, selected);

                char label[128];
                snprintf(label, sizeof(label), "#%d  %s", index + 1, ped.Display.c_str());
                DrawText(label, PanelX + PadX, rowY + 0.0066f, 0.230f,
                    selected ? ar : tr, selected ? ag : tg, selected ? ab : tb, 255,
                    GtaUniText::AlignLeft, (rightEdge - (PanelX + PadX)) - 0.056f);

                float distance = DistanceTo(ped.Ped);
                char meta[64];
                meta[0] = '\0';
                if (distance >= 0.0f && ped.Invincible)
                    snprintf(meta, sizeof(meta), "+  %.0f%s", distance, Localize::Get(Str::Distance).c_str());
                else if (distance >= 0.0f)
                    snprintf(meta, sizeof(meta), "%.0f%s", distance, Localize::Get(Str::Distance).c_str());
                else if (ped.Invincible)
                    snprintf(meta, sizeof(meta), "+");

                if (meta[0] != '\0')
                {
                    DrawText(meta, rightEdge, rowY + 0.0084f, 0.175f,
                        ped.Invincible ? ar : tr, ped.Invincible ? ag : tg, ped.Invincible ? ab : tb,
                        ped.Invincible ? 225 : 140, GtaUniText::AlignRight, 0.052f);
                }
            }
            DrawScrollbar(listTop, visibleRows, total, g_spawnedScroll);
        }

        DrawHints({ Str::HintSpawned }, PanelY, panelH);

        if (total > 0 && g_spawnedSelected >= 0 && g_spawnedSelected < total)
        {
            const auto& sp = peds[g_spawnedSelected];
            for (const auto& entry : PedIndex::Entries())
            {
                if (entry.Hash == sp.Model)
                {
                    DrawPreviewCard(entry.Model, entry.Display);
                    break;
                }
            }
        }
    }

    void DrawAnimations()
    {
        const auto& list = Animations::List();
        int total = static_cast<int>(list.size());
        int visibleRows = std::min<int>(MaxRows, total);
        int rowsForHeight = std::max(1, visibleRows);
        bool hasScrollbar = total > MaxRows;

        float footH = FooterLineH + 0.003f;
        float panelH = HeaderH + SubBarH + ListTopPad + rowsForHeight * RowH + ListBottomPad + footH;

        char badge[24];
        snprintf(badge, sizeof(badge), "%d/%d", total > 0 ? g_animSelected + 1 : 0, total);
        DrawChrome(Localize::Get(Str::AnimationsTitle), badge, panelH, false);
        float listTop = PanelY + HeaderH + SubBarH + ListTopPad;

        int tr, tg, tb, ar, ag, ab;
        Get(g_text, tr, tg, tb);
        Get(g_accent, ar, ag, ab);

        if (list.empty())
        {
            DrawText("animations.txt is empty", PanelX + PadX, listTop + 0.008f, 0.210f, tr, tg, tb, 160,
                GtaUniText::AlignLeft, InnerW);
        }
        else
        {
            float labelW = InnerW - (hasScrollbar ? 0.006f : 0.0f);
            for (int row = 0; row < visibleRows; row++)
            {
                int index = g_animScroll + row;
                if (index >= total) break;

                bool selected = index == g_animSelected;
                float rowY = listTop + row * RowH;

                DrawRowHighlight(rowY, selected);
                DrawText(list[index].Label, PanelX + PadX, rowY + 0.0066f, 0.228f,
                    selected ? ar : tr, selected ? ag : tg, selected ? ab : tb, 255,
                    GtaUniText::AlignLeft, labelW);
            }
            DrawScrollbar(listTop, visibleRows, total, g_animScroll);
        }

        DrawHints({ Str::HintActions }, PanelY, panelH);
    }

    /// Combined male+female voice list, so the right one is always available.
    std::vector<VoicePreset> BuildVoiceList()
    {
        std::vector<VoicePreset> list;
        list.push_back({ "", "Default (from metadata)" });

        for (const auto& preset : Voices::Male())
        {
            if (preset.Group.empty()) continue;
            list.push_back({ preset.Group, "M  " + preset.Label });
        }
        for (const auto& preset : Voices::Female())
        {
            if (preset.Group.empty()) continue;
            if (preset.Group == "silent_pvg") continue;   // already added from male list
            list.push_back({ preset.Group, "F  " + preset.Label });
        }

        return list;
    }

    void DrawVoice()
    {
        std::vector<VoicePreset> list = BuildVoiceList();
        int total = static_cast<int>(list.size());
        int visibleRows = std::min<int>(MaxRows, total);
        int rowsForHeight = std::max(1, visibleRows);
        bool hasScrollbar = total > MaxRows;

        float footH = 2.0f * FooterLineH + 0.003f;
        float panelH = HeaderH + SubBarH + ListTopPad + rowsForHeight * RowH + ListBottomPad + footH;

        char badge[24];
        snprintf(badge, sizeof(badge), "%d/%d", total > 0 ? g_voiceSelected + 1 : 0, total);
        DrawChrome(Localize::Get(Str::VoiceTitle), badge, panelH, false);
        float listTop = PanelY + HeaderH + SubBarH + ListTopPad;

        int tr, tg, tb, ar, ag, ab;
        Get(g_text, tr, tg, tb);
        Get(g_accent, ar, ag, ab);

        if (g_voiceSelected >= total) g_voiceSelected = total - 1;
        if (g_voiceSelected < g_voiceScroll) g_voiceScroll = g_voiceSelected;
        if (g_voiceSelected >= g_voiceScroll + MaxRows) g_voiceScroll = g_voiceSelected - MaxRows + 1;

        float labelW = InnerW - (hasScrollbar ? 0.006f : 0.0f);
        for (int row = 0; row < visibleRows; row++)
        {
            int index = g_voiceScroll + row;
            if (index >= total) break;

            bool selected = index == g_voiceSelected;
            float rowY = listTop + row * RowH;

            DrawRowHighlight(rowY, selected);
            DrawText(list[index].Label, PanelX + PadX, rowY + 0.0066f, 0.228f,
                selected ? ar : tr, selected ? ag : tg, selected ? ab : tb, 255,
                GtaUniText::AlignLeft, labelW);
        }
        DrawScrollbar(listTop, visibleRows, total, g_voiceScroll);

        DrawHints({ Str::PreviewHint, Str::HintActions }, PanelY, panelH);
    }

    int ZoomIndexFromValue(float value)
    {
        int best = 2;
        float bestDelta = 1000.0f;
        for (int i = 0; i < g_zoomCount; i++)
        {
            float delta = std::abs(g_zoomSteps[i] - value);
            if (delta < bestDelta) { bestDelta = delta; best = i; }
        }
        return best;
    }

    void DrawSettings(const PedLoaderConfig& config)
    {
        const int rows = 10;
        float footH = FooterLineH + 0.003f;
        float panelH = HeaderH + SubBarH + ListTopPad + rows * RowH + ListBottomPad + footH;
        DrawChrome(std::string(), std::string(), panelH, true);

        float listTop = PanelY + HeaderH + SubBarH + ListTopPad;

        for (int i = 0; i < rows; i++)
        {
            DrawRowHighlight(listTop + i * RowH, i == g_settingsSelected);
        }

        int tr, tg, tb, ar, ag, ab;
        Get(g_text, tr, tg, tb);
        Get(g_accent, ar, ag, ab);

        auto label = [&](int index, const std::string& text, float maxW)
        {
            bool selected = index == g_settingsSelected;
            DrawText(text, PanelX + PadX, listTop + index * RowH + 0.0066f, 0.225f,
                selected ? ar : tr, selected ? ag : tg, selected ? ab : tb, 255,
                GtaUniText::AlignLeft, maxW);
        };

        const float splitLabelW = InnerW - 0.086f;
        label(0, Localize::Get(Str::Language_), splitLabelW);
        label(1, Localize::Get(Str::BackgroundColour), splitLabelW);
        label(2, Localize::Get(Str::AccentColour), splitLabelW);
        label(3, Localize::Get(Str::TextColour), splitLabelW);
        label(4, Localize::Get(Str::ShowHints), splitLabelW);
        label(5, Localize::Get(Str::CameraZoom), splitLabelW);
        label(6, Localize::Get(Str::CameraMotion), splitLabelW);
        label(7, Localize::Get(Str::ResetColours), InnerW);
        label(8, Localize::Get(Str::SaveSettings), InnerW);
        label(9, Localize::Get(Str::Back), InnerW);

        DrawValue(std::string("< ") + Localize::LanguageLabel(Localize::CurrentLanguage()) + " >", listTop, 0.080f);
        DrawValue(std::string("< ") + (config.ShowHints ? Localize::Get(Str::On) : Localize::Get(Str::Off)) + " >",
            listTop + 4 * RowH, 0.080f);

        char zoom[24];
        snprintf(zoom, sizeof(zoom), "< %.1fx >", config.CameraDistance);
        DrawValue(zoom, listTop + 5 * RowH, 0.080f);
        DrawValue(std::string("< ") + (config.CameraBob ? Localize::Get(Str::MotionBob) : Localize::Get(Str::MotionStatic)) + " >",
            listTop + 6 * RowH, 0.080f);

        // Bordered swatches + right-aligned hex code for background, accent, and text.
        COLORREF swatches[3] = { g_editBackground, g_editAccent, g_editText };
        float rightEdge = PanelX + PanelW - PadX;
        for (int i = 0; i < 3; i++)
        {
            float rowY = listTop + (i + 1) * RowH;
            int r, g, b;
            Get(swatches[i], r, g, b);

            const float swW = 0.013f;
            const float swH = 0.013f;
            float swX = rightEdge - 0.045f - swW;
            float swY = rowY + (RowH - swH) * 0.5f;
            DrawRect(swX - 0.0008f, swY - 0.0012f, swW + 0.0016f, swH + 0.0024f, 110, 110, 120, 220);
            DrawRect(swX, swY, swW, swH, r, g, b, 255);

            char hex[16];
            snprintf(hex, sizeof(hex), "#%02X%02X%02X", r, g, b);
            DrawText(hex, rightEdge, rowY + 0.0080f, 0.180f, tr, tg, tb, 165,
                GtaUniText::AlignRight, 0.042f);
        }

        DrawHints({ Str::HintSettings }, PanelY, panelH);
    }

    void DrawColour()
    {
        COLORREF colour = g_colour == 0 ? g_editBackground
            : g_colour == 1 ? g_editAccent : g_editText;

        const int rows = 3;
        float previewBandH = 0.030f;
        float footH = 2.0f * FooterLineH + 0.003f;
        float panelH = HeaderH + SubBarH + ListTopPad + rows * RowH + previewBandH + ListBottomPad + footH;

        const char* title = g_colour == 0 ? Localize::Get(Str::BackgroundColour).c_str()
            : g_colour == 1 ? Localize::Get(Str::AccentColour).c_str()
            : Localize::Get(Str::TextColour).c_str();
        char hex[16];
        snprintf(hex, sizeof(hex), "#%02X%02X%02X", GetRValue(colour), GetGValue(colour), GetBValue(colour));
        DrawChrome(title, hex, panelH, false);

        float listTop = PanelY + HeaderH + SubBarH + ListTopPad;
        int tr, tg, tb, ar, ag, ab;
        Get(g_text, tr, tg, tb);
        Get(g_accent, ar, ag, ab);

        Str names[3] = { Str::ChannelRed, Str::ChannelGreen, Str::ChannelBlue };

        for (int i = 0; i < 3; i++)
        {
            bool selected = i == g_channel;
            float rowY = listTop + i * RowH;

            DrawRowHighlight(rowY, selected);

            DrawText(Localize::Get(names[i]), PanelX + PadX, rowY + 0.0066f, 0.225f,
                selected ? ar : tr, selected ? ag : tg, selected ? ab : tb, 255,
                GtaUniText::AlignLeft, 0.056f);

            int value = GetChannel(colour, i);
            float barX = PanelX + 0.072f;
            float barW = 0.114f;
            float barH = 0.0055f;
            float barY = rowY + (RowH - barH) * 0.5f;
            DrawRect(barX, barY, barW, barH, 45, 45, 50, 255);
            DrawRect(barX, barY, barW * (value / 255.0f), barH,
                i == 0 ? std::max(70, value) : 45,
                i == 1 ? std::max(70, value) : 45,
                i == 2 ? std::max(70, value) : 45, 255);

            char text[16];
            snprintf(text, sizeof(text), "%d", value);
            DrawText(text, PanelX + PanelW - PadX, rowY + 0.0074f, 0.200f, tr, tg, tb, 210,
                GtaUniText::AlignRight, 0.028f);
        }

        float previewY = listTop + 3 * RowH + 0.008f;
        float swH = 0.014f;
        DrawRect(PanelX + PadX - 0.0008f, previewY - 0.0012f, InnerW + 0.0016f, swH + 0.0024f, 110, 110, 120, 220);
        DrawRect(PanelX + PadX, previewY, InnerW, swH,
            GetRValue(colour), GetGValue(colour), GetBValue(colour), 255);

        DrawHints({ Str::AdjustHint, Str::HintSettings }, PanelY, panelH);
    }

    void OpenUrl(const char* url)
    {
        ShellExecuteA(nullptr, "open", url, nullptr, nullptr, SW_SHOWNORMAL);
    }

    void DrawUpdate()
    {
        const char* labels[4] =
        {
            "Sensin links: https://bio.site/Sensin.mod",
            "Update mod",
            "Github",
            Localize::Get(Str::Back).c_str()
        };
        const int rows = 4;
        float footH = FooterLineH + 0.003f;
        float panelH = HeaderH + SubBarH + ListTopPad + rows * RowH + ListBottomPad + footH;
        DrawChrome(std::string(), std::string(), panelH, true);

        float listTop = PanelY + HeaderH + SubBarH + ListTopPad;
        for (int i = 0; i < rows; i++)
        {
            DrawMenuItem(labels[i], listTop + i * RowH, i == g_updateSelected, true, i < 3);
        }

        DrawHints({ Str::HintActions }, PanelY, panelH);
    }

    void ApplyColoursToConfig(PedLoaderConfig& config)
    {
        config.Background = g_editBackground;
        config.Accent = g_editAccent;
        config.TextColor = g_editText;
        g_background = g_editBackground;
        g_accent = g_editAccent;
        g_text = g_editText;
    }

    void ResetColours(PedLoaderConfig& config)
    {
        g_editBackground = RGB(0, 0, 0);
        g_editAccent = RGB(255, 255, 255);
        g_editText = RGB(255, 255, 255);
        ApplyColoursToConfig(config);
        Spawn::SetStatus(Localize::Get(Str::ColoursReset).c_str(), false);
    }

    void SaveSettings(PedLoaderConfig& config)
    {
        ApplyColoursToConfig(config);

        std::vector<std::pair<std::string, std::string>> values;
        values.push_back({ "Language", Localize::LanguageName(Localize::CurrentLanguage()) });
        values.push_back({ "BackgroundColor", IniFile::ColourToHex(config.Background) });
        values.push_back({ "AccentColor", IniFile::ColourToHex(config.Accent) });
        values.push_back({ "TextColor", IniFile::ColourToHex(config.TextColor) });
        values.push_back({ "ShowHints", config.ShowHints ? "true" : "false" });
        values.push_back({ "CameraMotion", config.CameraBob ? "bob" : "static" });
        values.push_back({ "CameraDistance", std::to_string(config.CameraDistance).substr(0, 4) });

        bool ok = IniFile::Save(values);
        Spawn::SetStatus(Localize::Get(Str::Saved).c_str(), !ok);
    }

    /// Adds or removes the ped from AutoSpawn and writes the list back to
    /// PedLoader.ini, so a startup spawn can be undone without editing the file.
    void ToggleAutoSpawn(PedLoaderConfig& config, const std::string& model)
    {
        bool nowOn = true;

        auto it = std::find_if(config.AutoSpawn.begin(), config.AutoSpawn.end(),
            [&](const std::string& entry)
            {
                return entry.size() == model.size() &&
                    std::equal(entry.begin(), entry.end(), model.begin(), [](char a, char b)
                    {
                        return std::tolower(static_cast<unsigned char>(a)) ==
                            std::tolower(static_cast<unsigned char>(b));
                    });
            });

        if (it != config.AutoSpawn.end())
        {
            config.AutoSpawn.erase(it);
            nowOn = false;
        }
        else
        {
            config.AutoSpawn.push_back(model);
        }

        std::string joined;
        for (size_t i = 0; i < config.AutoSpawn.size(); i++)
        {
            if (i > 0) joined += ",";
            joined += config.AutoSpawn[i];
        }

        std::vector<std::pair<std::string, std::string>> values;
        values.push_back({ "AutoSpawn", joined });
        bool saved = IniFile::Save(values);

        char message[220];
        snprintf(message, sizeof(message), "%s: %s", Localize::Get(Str::SpawnAtStart).c_str(),
            Localize::Get(nowOn ? Str::On : Str::Off).c_str());
        Spawn::SetStatus(message, !saved);
    }

    void RunPedAction(int index, PedLoaderConfig& config)
    {
        const PedEntry* entry = SelectedEntry();
        if (entry == nullptr) return;

        switch (index)
        {
        case 0:   // Spawn near me
            Spawn::Request(entry->Hash, entry->Display, SpawnAction::SpawnNpc, config.SpawnDistance, false, CompanionRole::None);
            break;
        case 1:   // Play as this ped
            Spawn::Request(entry->Hash, entry->Display, SpawnAction::PlayAs, config.SpawnDistance, false, CompanionRole::None);
            break;
        case ActionSpawnAtStart:
            ToggleAutoSpawn(config, entry->Model);
            break;
        default:
            break;
        }
    }

    int CurrentSpawnedPed()
    {
        const auto& peds = SpawnedPeds::All();
        if (g_spawnedSelected < 0 || g_spawnedSelected >= static_cast<int>(peds.size())) return 0;
        return peds[g_spawnedSelected].Ped;
    }

    void RunSpawnedAction(int index, PedLoaderConfig& config)
    {
        int ped = CurrentSpawnedPed();
        if (ped == 0) return;

        uint32_t modelHash = 0;
        std::string displayName;
        for (const auto& sp : SpawnedPeds::All())
        {
            if (sp.Ped == ped) { modelHash = sp.Model; displayName = sp.Display; break; }
        }

        switch (index)
        {
        case 0:   // Look at this ped
            CamFocus::FocusOn(ped, config.CameraDistance, config.CameraBob);
            break;

        case 1:   // Invincible toggle
        {
            bool now = !SpawnedPeds::IsInvincible(ped);
            PedActions::SetInvincible(ped, now);
            SpawnedPeds::SetInvincible(ped, now);
            Spawn::SetStatus(std::string(Localize::Get(Str::Invincible)).append(": ").append(
                Localize::Get(now ? Str::On : Str::Off)).c_str(), false);
            break;
        }

        case 2:   // Remove clothes (if supported)
            PedActions::RemoveClothes(ped);
            Spawn::SetStatus(Localize::Get(Str::RemoveClothes).c_str(), false);
            break;

        case 3:   // Make follower / dismiss
        {
            const Companion* comp = Relations::Find(ped);
            if (comp != nullptr && comp->Role == CompanionRole::Follower)
            {
                Relations::Dismiss(ped);
                Spawn::SetStatus(Localize::Get(Str::Dismissed).c_str(), false);
            }
            else if (Relations::AddFollower(ped, modelHash, displayName, CompanionRole::Follower))
            {
                Spawn::SetStatus((displayName + " " + Localize::Get(Str::NowFollowing)).c_str(), false);
            }
            break;
        }

        case 4:   // Make guard / dismiss
        {
            const Companion* comp = Relations::Find(ped);
            if (comp != nullptr && comp->Role == CompanionRole::Guard)
            {
                Relations::Dismiss(ped);
                Spawn::SetStatus(Localize::Get(Str::Dismissed).c_str(), false);
            }
            else if (Relations::AddFollower(ped, modelHash, displayName, CompanionRole::Guard))
            {
                Spawn::SetStatus((displayName + " " + Localize::Get(Str::NowGuard)).c_str(), false);
            }
            break;
        }

        case 5:   // Give all weapons
            PedActions::GiveAllWeapons(ped);
            Spawn::SetStatus(Localize::Get(Str::WeaponsGiven).c_str(), false);
            break;

        case 6:   // Set voice -> submenu
            g_voiceSelected = 0;
            g_voiceScroll = 0;
            g_view = View::Voice;
            return;

        case 7:   // Play animation -> submenu
            if (!Animations::Empty())
            {
                g_animSelected = 0;
                g_animScroll = 0;
                g_view = View::Animation;
                return;
            }
            break;

        case 8:   // Delete this ped
            Relations::Dismiss(ped);
            SpawnedPeds::Remove(ped, true);
            Spawn::SetStatus(Localize::Get(Str::Deleted).c_str(), false);
            if (g_spawnedSelected >= SpawnedPeds::Count())
            {
                g_spawnedSelected = std::max(0, SpawnedPeds::Count() - 1);
            }
            break;

        case 9:   // Delete all
            CamFocus::Release();
            Relations::DismissAll();
            SpawnedPeds::RemoveAll(true);
            g_spawnedSelected = 0;
            g_spawnedScroll = 0;
            Spawn::SetStatus(Localize::Get(Str::Deleted).c_str(), false);
            break;

        default:
            CamFocus::Release();
            break;
        }
    }

    bool TryChar(DWORD vk, char& c)
    {
        if (vk >= 'A' && vk <= 'Z') { c = static_cast<char>(std::tolower(static_cast<int>(vk))); return true; }
        if (vk >= '0' && vk <= '9') { c = static_cast<char>(vk); return true; }
        if (vk == VK_SPACE) { c = ' '; return true; }
        return false;
    }

    void CloseMenu()
    {
        g_open = false;
        g_previewCacheModel.clear();
        g_previewCachePath.clear();
        CamFocus::Release();
    }
}

namespace Menu
{
    bool IsOpen() { return g_open; }

    void Tick(PedLoaderConfig& config)
    {
        // Always follow the live config so saved changes take effect immediately.
        g_accent = config.Accent;
        g_text = config.TextColor;
        g_background = config.Background;

        if (UI::IS_PAUSE_MENU_ACTIVE()) return;

        char ignored = 0;
        bool printableMenuKey = TryChar(config.MenuKey, ignored);

        if (!g_open)
        {
            if (!IsKeyJustUp(config.MenuKey) &&
                !(config.MenuKey2 != 0 && IsKeyJustUp(config.MenuKey2))) return;

            g_open = true;
            g_view = View::List;
            g_tab = 0;
            g_editAccent = config.Accent;
            g_editText = config.TextColor;
            g_editBackground = config.Background;
            RebuildFilter(true);
        }

        if (!printableMenuKey && IsKeyJustUp(config.MenuKey))
        {
            CloseMenu();
            return;
        }
        if (config.MenuKey2 != 0 && !TryChar(config.MenuKey2, ignored) && IsKeyJustUp(config.MenuKey2))
        {
            CloseMenu();
            return;
        }

        CONTROLS::DISABLE_ALL_CONTROL_ACTIONS(0);

        if (PedIndex::Entries().size() != g_lastEntryCount)
        {
            g_lastEntryCount = PedIndex::Entries().size();
            RebuildFilter(true);
        }

        bool controlDown = IsKeyDown(VK_CONTROL);
        bool topLevel = g_view == View::List || g_view == View::Spawned || g_view == View::Settings || g_view == View::Update;

        if (topLevel && NavRight())
        {
            g_tab = (g_tab + 1) % TabCount;
            g_view = g_tab == 0 ? View::List : g_tab == 1 ? View::Spawned : g_tab == 2 ? View::Settings : View::Update;
            CamFocus::Release();
        }
        if (topLevel && NavLeft())
        {
            g_tab = (g_tab + TabCount - 1) % TabCount;
            g_view = g_tab == 0 ? View::List : g_tab == 1 ? View::Spawned : g_tab == 2 ? View::Settings : View::Update;
            CamFocus::Release();
        }

        switch (g_view)
        {
        case View::List:
        {
            if (IsKeyJustUp(VK_ESCAPE)) { CloseMenu(); return; }

            if (IsKeyJustUp(VK_BACK))
            {
                if (g_filter.empty()) { CloseMenu(); return; }
                g_filter.pop_back();
                RebuildFilter(true);
            }

            if (IsKeyJustUp(VK_DELETE)) { g_filter.clear(); RebuildFilter(true); }

            if (EnterPressed())
            {
                if (controlDown)
                {
                    const PedEntry* entry = SelectedEntry();
                    if (entry != nullptr) Spawn::Request(entry->Hash, entry->Display, SpawnAction::PlayAs, 2.0f);
                }
                else
                {
                    g_actionSelected = 0;
                    g_view = View::Actions;
                }
                break;
            }

            int count = static_cast<int>(g_filtered.size());
            if (NavUp()) Move(g_selected, g_scroll, count, -1);
            if (NavDown()) Move(g_selected, g_scroll, count, 1);
            if (IsKeyJustUp(VK_PRIOR)) Move(g_selected, g_scroll, count, -MaxRows);
            if (IsKeyJustUp(VK_NEXT)) Move(g_selected, g_scroll, count, MaxRows);
            if (IsKeyJustUp(VK_HOME)) { g_selected = 0; g_scroll = 0; }
            if (IsKeyJustUp(VK_END))
            {
                g_selected = count - 1;
                if (g_selected < 0) g_selected = 0;
                g_scroll = std::max(0, g_selected - MaxRows + 1);
            }

            if (!controlDown && g_filter.size() < 32)
            {
                for (DWORD vk = 'A'; vk <= 'Z'; vk++)
                {
                    char c;
                    if (TryChar(vk, c) && IsKeyJustUp(vk)) { g_filter.push_back(c); RebuildFilter(true); break; }
                }
                for (DWORD vk = '0'; vk <= '9'; vk++)
                {
                    char c;
                    if (TryChar(vk, c) && IsKeyJustUp(vk)) { g_filter.push_back(c); RebuildFilter(true); break; }
                }
                if (IsKeyJustUp(VK_SPACE)) { g_filter.push_back(' '); RebuildFilter(true); }
            }

            DrawList();
            break;
        }

        case View::Actions:
        {
            auto actions = BuildPedActions();
            int count = static_cast<int>(actions.size());

            if (NavUp()) g_actionSelected = (g_actionSelected + count - 1) % count;
            if (NavDown()) g_actionSelected = (g_actionSelected + 1) % count;

            if (IsKeyJustUp(VK_ESCAPE) || IsKeyJustUp(VK_BACK)) { g_view = View::List; break; }

            if (EnterPressed())
            {
                RunPedAction(g_actionSelected, config);
                g_view = View::List;
                break;
            }

            std::vector<std::string> labels;
            for (auto action : actions) labels.push_back(Localize::Get(action));

            const PedEntry* entry = SelectedEntry();
            if (entry != nullptr && static_cast<int>(labels.size()) > ActionSpawnAtStart)
            {
                labels[ActionSpawnAtStart] = std::string(Localize::Get(Str::SpawnAtStart)) + ": " +
                    Localize::Get(IsAutoSpawnModel(entry->Model, config) ? Str::On : Str::Off);
            }

            DrawActionList(labels, entry == nullptr ? std::string() : entry->Display,
                { Str::HintActions });
            break;
        }

        case View::Spawned:
        {
            int count = SpawnedPeds::Count();

            if (NavUp()) Move(g_spawnedSelected, g_spawnedScroll, count, -1);
            if (NavDown()) Move(g_spawnedSelected, g_spawnedScroll, count, 1);
            if (IsKeyJustUp(VK_PRIOR)) Move(g_spawnedSelected, g_spawnedScroll, count, -MaxRows);
            if (IsKeyJustUp(VK_NEXT)) Move(g_spawnedSelected, g_spawnedScroll, count, MaxRows);

            int ped = CurrentSpawnedPed();
            if (CamFocus::IsActive() && ped != 0)
            {
                CamFocus::Tick(ped, config.CameraDistance, config.CameraBob);
            }

            if (IsKeyJustUp(VK_ESCAPE)) { CamFocus::Release(); CloseMenu(); return; }

            if (IsKeyJustUp(VK_BACK))
            {
                CamFocus::Release();
                g_view = View::List;
                g_tab = 0;
                break;
            }

            if (EnterPressed() && count > 0)
            {
                g_actionSelected = 0;
                g_view = View::SpawnedActions;
                break;
            }

            DrawSpawned();
            break;
        }

        case View::SpawnedActions:
        {
            if (CurrentSpawnedPed() == 0)
            {
                CamFocus::Release();
                g_view = View::Spawned;
                break;
            }

            auto labels = BuildSpawnedActionLabels();
            int count = static_cast<int>(labels.size());

            if (NavUp()) g_actionSelected = (g_actionSelected + count - 1) % count;
            if (NavDown()) g_actionSelected = (g_actionSelected + 1) % count;

            if (IsKeyJustUp(VK_ESCAPE) || IsKeyJustUp(VK_BACK)) { g_view = View::Spawned; break; }

            if (EnterPressed())
            {
                RunSpawnedAction(g_actionSelected, config);
                if (g_view == View::SpawnedActions) g_view = View::Spawned;
                break;
            }

            DrawActionList(labels, std::string(), { Str::HintActions }, { 6, 7 });
            break;
        }

        case View::Voice:
        {
            std::vector<VoicePreset> list = BuildVoiceList();
            int count = static_cast<int>(list.size());

            int previous = g_voiceSelected;
            if (NavUp()) Move(g_voiceSelected, g_voiceScroll, count, -1);
            if (NavDown()) Move(g_voiceSelected, g_voiceScroll, count, 1);

            if (IsKeyJustUp(VK_ESCAPE) || IsKeyJustUp(VK_BACK)) { g_view = View::SpawnedActions; break; }

            // Hearing the voice is the only way to know whether it fits the ped,
            // so every change of selection speaks one line in that voice.
            if (g_voiceSelected != previous && g_voiceSelected >= 0 && g_voiceSelected < count)
            {
                Voices::Preview(CurrentSpawnedPed(), list[g_voiceSelected].Group);
            }

            if (EnterPressed())
            {
                int ped = CurrentSpawnedPed();
                if (ped != 0 && g_voiceSelected >= 0 && g_voiceSelected < count)
                {
                    const std::string& group = list[g_voiceSelected].Group;
                    Voices::Apply(ped, group);
                    char message[200];
                    snprintf(message, sizeof(message), "%s: %s", Localize::Get(Str::SetVoice).c_str(),
                        group.empty() ? "Default" : list[g_voiceSelected].Label.c_str());
                    Spawn::SetStatus(message, false);
                }
                g_view = View::SpawnedActions;
                break;
            }

            DrawVoice();
            break;
        }

        case View::Animation:
        {
            int count = static_cast<int>(Animations::List().size());

            if (NavUp()) Move(g_animSelected, g_animScroll, count, -1);
            if (NavDown()) Move(g_animSelected, g_animScroll, count, 1);

            if (IsKeyJustUp(VK_ESCAPE) || IsKeyJustUp(VK_BACK)) { g_view = View::SpawnedActions; break; }

            if (EnterPressed())
            {
                int ped = CurrentSpawnedPed();
                if (ped != 0) Animations::Play(ped, g_animSelected);
                g_view = View::Spawned;
                break;
            }

            DrawAnimations();
            break;
        }

        case View::Settings:
        {
            const int count = 10;

            if (NavUp()) g_settingsSelected = (g_settingsSelected + count - 1) % count;
            if (NavDown()) g_settingsSelected = (g_settingsSelected + 1) % count;

            if (IsKeyJustUp(VK_BACK)) { g_view = View::List; g_tab = 0; break; }
            if (IsKeyJustUp(VK_ESCAPE)) { CloseMenu(); return; }

            if (EnterPressed())
            {
                switch (g_settingsSelected)
                {
                case 0:
                {
                    Language next = Localize::NextLanguage(Localize::CurrentLanguage());
                    Localize::SetLanguage(next);
                    GtaUniText::SetRtl(Localize::IsRightToLeft());
                    config.Lang = next;
                    break;
                }
                case 1: g_colour = 0; g_channel = 0; g_view = View::Colour; break;
                case 2: g_colour = 1; g_channel = 0; g_view = View::Colour; break;
                case 3: g_colour = 2; g_channel = 0; g_view = View::Colour; break;
                case 4:
                    config.ShowHints = !config.ShowHints;
                    SpawnedPeds::SetHintsVisible(config.ShowHints);
                    break;
                case 5:
                {
                    int index = ZoomIndexFromValue(config.CameraDistance);
                    config.CameraDistance = g_zoomSteps[(index + 1) % g_zoomCount];
                    break;
                }
                case 6:
                    config.CameraBob = !config.CameraBob;
                    break;
                case 7:
                    ResetColours(config);
                    break;
                case 8:
                    SaveSettings(config);
                    break;
                default:
                    g_view = View::List;
                    g_tab = 0;
                    break;
                }
                break;
            }

            DrawSettings(config);
            break;
        }

        case View::Colour:
        {
            COLORREF colour = g_colour == 0 ? g_editBackground
                : g_colour == 1 ? g_editAccent : g_editText;

            if (NavUp()) g_channel = (g_channel + 2) % 3;
            if (NavDown()) g_channel = (g_channel + 1) % 3;

            int step = controlDown ? 1 : 8;
            if (NavLeft()) SetChannel(colour, g_channel, GetChannel(colour, g_channel) - step);
            if (NavRight()) SetChannel(colour, g_channel, GetChannel(colour, g_channel) + step);

            if (g_colour == 0) g_editBackground = colour;
            else if (g_colour == 1) g_editAccent = colour;
            else g_editText = colour;

            // Apply on every change so the panel recolours while you adjust it,
            // not only after leaving the editor.
            ApplyColoursToConfig(config);

            if (IsKeyJustUp(VK_ESCAPE) || IsKeyJustUp(VK_BACK) || EnterPressed())
            {
                g_view = View::Settings;
                break;
            }

            DrawColour();
            break;
        }

        case View::Update:
        {
            const int count = 4;

            if (NavUp()) g_updateSelected = (g_updateSelected + count - 1) % count;
            if (NavDown()) g_updateSelected = (g_updateSelected + 1) % count;

            if (IsKeyJustUp(VK_BACK)) { g_view = View::List; g_tab = 0; break; }
            if (IsKeyJustUp(VK_ESCAPE)) { CloseMenu(); return; }

            if (EnterPressed())
            {
                switch (g_updateSelected)
                {
                case 0: OpenUrl("https://bio.site/Sensin.mod"); break;
                case 1: OpenUrl("https://www.nexusmods.com/profile/Itssensin/mods"); break;
                case 2: OpenUrl("https://github.com/akaSensin"); break;
                default: g_view = View::List; g_tab = 0; break;
                }
                break;
            }

            DrawUpdate();
            break;
        }
        }
    }
}
