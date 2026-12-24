/*
	Adding Arabic to an existing mod - the smallest possible change.

	Nothing here is specific to Cam Control. Copy gtaunitext.h / gtaunitext.cpp
	into your project, add them to the .vcxproj, and make the three changes
	below. Your existing UI::_DRAW_TEXT calls keep working untouched.

	Build requirements (identical to any ScriptHookV plugin):
	    /utf-8                                     source and string literals are UTF-8
	    d3d11.lib dxgi.lib d2d1.lib dwrite.lib
	    windowscodecs.lib d3dcompiler.lib
*/

#include "main.h"          // ScriptHookV SDK
#include "gtaunitext.h"

#include "natives.h"

#include <windows.h>

// Defined at the bottom of the file; DllMain registers it.
static void ScriptMain();

// ---------------------------------------------------------------------------
// CHANGE 1 - your logger (or pass nullptr and skip this)
// ---------------------------------------------------------------------------
static void UniTextLog(const char *line)
{
	// Whatever you use. Without one, a failure is silent.
	OutputDebugStringA(line);
	OutputDebugStringA("\n");
}

// ---------------------------------------------------------------------------
// CHANGE 2 - DllMain: configure once, register/unregister the callback
// ---------------------------------------------------------------------------
BOOL APIENTRY DllMain(HMODULE hInstance, DWORD reason, LPVOID lpReserved)
{
	switch (reason)
	{
	case DLL_PROCESS_ATTACH:
		GtaUniText::SetLogger(UniTextLog);
		GtaUniText::SetFont(L"Arial");   // carries full Arabic
		GtaUniText::SetRtl(true);        // Arabic is right-to-left
		GtaUniText::Register();          // must be on PROCESS_ATTACH
		scriptRegister(hInstance, ScriptMain);
		break;

	case DLL_PROCESS_DETACH:
		GtaUniText::Unregister(lpReserved != nullptr);
		scriptUnregister(hInstance);
		break;
	}
	return TRUE;
}

/*
	Arabic-specific setup is just SetRtl(true) plus an Arabic-capable font.
	DirectWrite does the shaping and the bidirectional ordering.
*/

// ---------------------------------------------------------------------------
// CHANGE 3 - your draw loop: BeginFrame() once, AddText() instead of the label
// ---------------------------------------------------------------------------
static void DrawMyMenu()
{
	static const int white[4] = { 255, 255, 255, 255 };

	// Once per frame, before anything is queued.
	GtaUniText::BeginFrame();

	// Panel background - unchanged, still a native.
	GRAPHICS::DRAW_RECT(0.5f, 0.5f, 0.4f, 0.3f, 0, 0, 0, 200);

	// Before: only Latin/Cyrillic could be drawn.
	//   UI::SET_TEXT_SCALE(0.0f, 0.30f);
	//   UI::SET_TEXT_COLOUR(255, 255, 255, 255);
	//   UI::_SET_TEXT_ENTRY("STRING");
	//   UI::_ADD_TEXT_COMPONENT_STRING("القائمة الرئيسية");
	//   UI::_DRAW_TEXT(0.30f, 0.40f);          // <- Arabic came out as nothing

	// After: one call. Same 0..1 coordinates, same 0..1 scale convention.
	GtaUniText::AddText("القائمة الرئيسية",     // UTF-8, straight from your source
		0.30f, 0.40f, 0.30f, white, GtaUniText::AlignLeft);

	// Right-aligned values work the same way the natives did.
	GtaUniText::AddText("50", 0.68f, 0.40f, 0.30f, white, GtaUniText::AlignRight);

	// Publish the frame atomically so the render thread never draws a partial queue.
	GtaUniText::EndFrame();
}

// ---------------------------------------------------------------------------
// Optional - keep the native path as a fallback.
//
// Worth doing: it costs nothing, and when the overlay is not needed (or has
// failed to initialise) the menu still draws something.
// ---------------------------------------------------------------------------
static void DrawTextAnyLanguage(const std::string &utf8, float x, float y, float scale)
{
	static const int white[4] = { 255, 255, 255, 255 };

	// "Does this language need the overlay?" is the host's decision - it knows
	// its own language setting. For example:
	const bool needsOverlay = true; // false when this string needs no overlay

	if (needsOverlay && !GtaUniText::Failed())
	{
		GtaUniText::AddText(utf8, x, y, scale, white, GtaUniText::AlignLeft);
		return;
	}

	UI::SET_TEXT_SCALE(0.0f, scale);
	UI::SET_TEXT_COLOUR(255, 255, 255, 255);
	UI::_SET_TEXT_ENTRY("STRING");
	UI::_ADD_TEXT_COMPONENT_STRING(const_cast<char *>(utf8.c_str()));
	UI::_DRAW_TEXT(x, y);
}

static void ScriptMain()
{
	while (true)
	{
		DrawMyMenu();
		WAIT(0);
	}
}
