#pragma once

#include <string>

#include "gtaunitext.h"

namespace TextDraw
{
    /// Registers the overlay. Call from DllMain attach.
    void Register();
    void Unregister(bool processExit = false);

    /// True when the DirectWrite overlay is unavailable and the game renderer is used.
    bool UsingFallback();
    bool IsRightToLeft();

    /// Clears the frame queue. Call once per frame before drawing.
    void BeginFrame();
    void EndFrame();

    /// Draws UTF-8 text at 0..1 screen coordinates. When maxWidth > 0, the
    /// DirectWrite overlay trims the text cleanly with an ellipsis inside that
    /// width for every language (including Arabic RTL and CJK).
    void Draw(const std::string& utf8, float x, float y, float scale, int r, int g, int b, int a,
              int align = GtaUniText::AlignLeft, float maxWidth = 0.0f, bool bold = false);
}
