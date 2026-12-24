/*
	gtaunitext - DirectWrite + WIC overlay for GTA V.
	Integrates Language-Support-Kit[Arabic] (atomic EndFrame, thread-safe config/render
	mutexes, device-reset recovery, LRU cache, safe Unregister) with Ped Loader V
	maxWidth ellipsis trimming, bold weight, and aspect-ratio preview images.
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

	void SetFont(const wchar_t *family);
	void SetRtl(bool rtl);
	void SetLogger(void (*logger)(const char *));

	void Register();
	void Unregister(bool processExit = false);
	void OnPresent(void *swapChain);

	void BeginFrame();
	void AddText(const std::string &utf8, float x, float y, float scale,
		const int col[4], int align, float maxWidth = 0.0f, bool bold = false);
	void AddImage(const std::wstring &path, float x, float y, float w, float h, int alpha = 255);
	void EndFrame();

	bool Failed();
}
