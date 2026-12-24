#include "TextDraw.h"

#include <windows.h>
#include <algorithm>

#include "Localization.h"
#include "Log.h"
#include "natives.h"

namespace
{
    void UniTextLog(const char* line)
    {
        Log::Info("gtaunitext: %s", line ? line : "");
    }

    bool g_registered = false;
}

namespace TextDraw
{
    void Register()
    {
        GtaUniText::SetLogger(UniTextLog);
        GtaUniText::SetFont(L"Segoe UI");
        GtaUniText::SetRtl(Localize::CurrentLanguage() == Language::Arabic);
        GtaUniText::Register();
        g_registered = true;
    }

    void Unregister(bool processExit)
    {
        if (!g_registered) return;
        GtaUniText::Unregister(processExit);
        g_registered = false;
    }

    bool UsingFallback() { return GtaUniText::Failed(); }

    bool IsRightToLeft() { return Localize::CurrentLanguage() == Language::Arabic; }

    void BeginFrame() { GtaUniText::BeginFrame(); }
    void EndFrame() { GtaUniText::EndFrame(); }

    void Draw(const std::string& utf8, float x, float y, float scale, int r, int g, int b, int a,
              int align, float maxWidth, bool bold)
    {
        if (utf8.empty()) return;

        if (!GtaUniText::Failed())
        {
            const int colour[4] = { r, g, b, a };
            GtaUniText::AddText(utf8, x, y, scale, colour, align, maxWidth, bold);
            return;
        }

        // Fallback: the game renderer cannot draw Arabic or CJK; Latin and Cyrillic still render.
        UI::SET_TEXT_FONT(0);
        UI::SET_TEXT_SCALE(0.0f, scale);
        UI::SET_TEXT_COLOUR(r, g, b, a);
        UI::SET_TEXT_CENTRE(align == GtaUniText::AlignCenter ? TRUE : FALSE);
        UI::SET_TEXT_RIGHT_JUSTIFY(align == GtaUniText::AlignRight ? TRUE : FALSE);
        if (maxWidth > 0.0f)
        {
            if (align == GtaUniText::AlignRight) UI::SET_TEXT_WRAP(std::max(0.0f, x - maxWidth), x);
            else if (align == GtaUniText::AlignCenter) UI::SET_TEXT_WRAP(std::max(0.0f, x - maxWidth * 0.5f), x + maxWidth * 0.5f);
            else UI::SET_TEXT_WRAP(x, x + maxWidth);
        }
        UI::SET_TEXT_DROPSHADOW(0, 0, 0, 0, 0);
        UI::SET_TEXT_EDGE(1, 0, 0, 0, 200);
        UI::_SET_TEXT_ENTRY(const_cast<char*>("STRING"));
        UI::_ADD_TEXT_COMPONENT_STRING(const_cast<char*>(utf8.c_str()));
        UI::_DRAW_TEXT(x, y);
    }
}
