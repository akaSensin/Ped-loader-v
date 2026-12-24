/*
	gtaunitext - draw Arabic text over GTA V.

	Drop-in overlay for ScriptHookV mods. Adds the text GTA V's own text engine
	cannot draw:

	    Arabic   right-to-left ordering + contextual glyph shaping

	Why this exists: GTA V's text engine is left-to-right and Latin/Cyrillic only.
	There is no native that fixes that, so the text has to be drawn by the mod
	itself - see README.md for the whole story and the two easy-to-miss details
	(no BGRA on GTA's device; RTL anchors to the layout box edge).

	HOW IT WORKS

	    script thread                    render thread (Present callback)
	    -------------                    -------------------------------
	    BeginFrame()                     take the latest complete frame
	    AddText(...)   --queue-->        lay the string out with DirectWrite
	    EndFrame()                       (does the RTL ordering + shaping)
	                                   -> rasterise into a WIC bitmap with
	                                      Direct2D SOFTWARE rendering, because
	                                      GTA's D3D11 device is created without
	                                      BGRA support and Direct2D cannot bind
	                                      to it
	                                   -> upload to a D3D11 texture
	                                   -> cache by (text, font, rtl, size, colour)
	                                   -> draw one textured quad per string

	Everything is best-effort. If a piece fails to initialise the overlay
	switches itself off, reports once through your logger, and Failed() returns
	true so you can fall back to the game's renderer.

	MINIMAL USE

	    // DllMain, DLL_PROCESS_ATTACH
	    GtaUniText::SetLogger(MyLog);
	    GtaUniText::SetFont(L"Arial");   // Arabic
	    GtaUniText::SetRtl(true);        // Arabic
	    GtaUniText::Register();

	    // DllMain, DLL_PROCESS_DETACH
	    GtaUniText::Unregister(lpReserved != nullptr);

	    // your draw code, every frame, on the script thread
	    GtaUniText::BeginFrame();
	    GtaUniText::AddText(u8"مرحبا", 0.02f, 0.10f, 0.30f, white, GtaUniText::AlignLeft);
	    GtaUniText::EndFrame();

	AddText coordinates are the same 0..1 screen space the game's natives use,
	so it is usually a straight swap for UI::_DRAW_TEXT.
*/

#pragma once

#include <string>

namespace GtaUniText
{
	enum Align
	{
		AlignLeft = 0,
		AlignRight = 1,
		AlignCenter = 2
	};

	// ---- host configuration (call any time; safe before Register) --------

	// Font family for every string. Arial ships with Windows and carries full
	// Arabic. If the family is not installed, DirectWrite substitutes one that
	// has the glyphs.
	void SetFont(const wchar_t *family);

	// Right-to-left reading direction. True for Arabic. DirectWrite performs the
	// glyph shaping regardless; this only sets the direction the line is ordered
	// in.
	void SetRtl(bool rtl);

	// Optional logger. nullptr silences the overlay. Handy while wiring it up:
	// the overlay draws in Present, where a breakpoint is awkward.
	void SetLogger(void (*logger)(const char *));

	// ---- lifecycle (register in DllMain) --------------------------------

	// Registers the swapchain Present callback. Must be called from
	// DLL_PROCESS_ATTACH.
	void Register();

	// Unregisters the callback and frees GPU/cache resources. Pass
	// (lpReserved != nullptr) from DLL_PROCESS_DETACH so process exit skips
	// taking mutexes or releasing COM objects under the OS loader lock.
	void Unregister(bool processExit = false);

	// Called on the render thread by the Present callback. Not for host code.
	void OnPresent(void *swapChain);

	// ---- script thread ---------------------------------------------------

	// Begins queueing a new frame. Call once per frame, before AddText calls.
	void BeginFrame();

	// Queues one string for this frame. Coordinates are 0..1 screen space.
	// `scale` is a GTA text scale, converted to pixels internally so a line
	// keeps the size it had on the native path. For AlignRight, x is the right
	// edge; for AlignCenter, x is the centre. The string is UTF-8.
	void AddText(const std::string &utf8, float x, float y, float scale,
		const int col[4], int align);

	// Optional but recommended: publishes the frame atomically so the render
	// thread never draws a half-populated frame. Call once after all AddText
	// calls for the tick. Legacy callers that omit EndFrame() still work.
	void EndFrame();

	// True once the overlay has given up (reported once through the logger,
	// never retried). Host code should then keep using the game's renderer.
	bool Failed();
}
