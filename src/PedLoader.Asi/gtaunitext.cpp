/*
	gtaunitext - DirectWrite + WIC overlay for GTA V (single file)
	Built on Language-Support-Kit[Arabic] by sensin, extended with per-run
	maxWidth ellipsis trimming, bold weight, and cached WIC preview images.
*/

#include "gtaunitext.h"

#include "main.h"

#include <windows.h>
#include <d3d11.h>
#include <dxgi.h>
#include <d2d1.h>
#include <d2d1helper.h>
#include <dwrite.h>
#include <wincodec.h>
#include <d3dcompiler.h>

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdarg>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <map>
#include <mutex>
#include <set>
#include <string>
#include <vector>

namespace
{
	using LoggerFn = void (*)(const char *);

	std::mutex   g_configMutex;
	std::wstring g_fontFamily = L"Segoe UI";
	bool         g_rtl = false;
	LoggerFn     g_logger = nullptr;

	std::wstring WidenUtf8(const char *utf8)
	{
		if (!utf8 || !*utf8)
			return std::wstring();

		const int len = MultiByteToWideChar(CP_UTF8, 0, utf8, -1, nullptr, 0);
		if (len <= 1)
			return std::wstring();

		std::wstring out(static_cast<size_t>(len), L'\0');
		const int written = MultiByteToWideChar(CP_UTF8, 0, utf8, -1, &out[0], len);
		if (written <= 1)
			return std::wstring();

		out.resize(static_cast<size_t>(written - 1));
		return out;
	}

	void Trace(const char *fmt, ...)
	{
		LoggerFn logger = nullptr;
		{
			std::lock_guard<std::mutex> lock(g_configMutex);
			logger = g_logger;
		}
		if (!logger)
			return;

		char body[1024];
		va_list args;
		va_start(args, fmt);
		_vsnprintf_s(body, sizeof(body), _TRUNCATE, fmt, args);
		va_end(args);
		logger(body);
	}

	int ClampByte(int v)
	{
		if (v < 0) return 0;
		if (v > 255) return 255;
		return v;
	}

	const char *kShaderSource =
		"cbuffer Params : register(b0)                                  \n"
		"{                                                              \n"
		"    float4 gRect;   // xy = top-left in NDC, zw = size in NDC   \n"
		"    float4 gColor;                                              \n"
		"};                                                             \n"
		"static const float2 kUV[6] =                                   \n"
		"{                                                              \n"
		"    float2(0,0), float2(1,0), float2(0,1),                     \n"
		"    float2(0,1), float2(1,0), float2(1,1)                      \n"
		"};                                                             \n"
		"struct VSOut { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; }; \n"
		"VSOut VSMain(uint id : SV_VertexID)                            \n"
		"{                                                              \n"
		"    VSOut o;                                                   \n"
		"    o.uv = kUV[id];                                            \n"
		"    o.pos = float4(gRect.xy + o.uv * gRect.zw, 0.0, 1.0);      \n"
		"    return o;                                                  \n"
		"}                                                              \n"
		"Texture2D    gTex  : register(t0);                             \n"
		"SamplerState gSamp : register(s0);                             \n"
		"float4 PSMain(VSOut i) : SV_TARGET                             \n"
		"{                                                              \n"
		"    return gTex.Sample(gSamp, i.uv) * gColor;                  \n"
		"}                                                              \n";

	const float  SCALE_TO_PX            = 0.062f;
	const float  PAD_X                  = 3.0f;
	const float  PAD_Y_FRAC             = 0.42f;
	const float  MIN_PX                 = 6.0f;
	const float  MAX_PX                 = 512.0f;
	const size_t MAX_QUEUE_ENTRIES      = 1024;
	const size_t MAX_IMAGE_QUEUE        = 16;
	const size_t MAX_CACHE_ENTRIES      = 256;
	const size_t HARD_MAX_CACHE_ENTRIES = 512;
	const size_t MAX_IMAGE_CACHE        = 32;
	const size_t MAX_WARN_TAGS          = 64;

	struct Queued
	{
		std::string text;
		float x;
		float y;
		float scale;
		int r, g, b, a;
		int align;
		float maxWidth;
		bool bold;
	};

	struct QueuedImage
	{
		std::wstring path;
		float x;
		float y;
		float w;
		float h;
		int alpha;
	};

	std::mutex               g_queueMutex;
	std::mutex               g_renderMutex;
	std::mutex               g_warnMutex;
	std::vector<Queued>      g_staging;
	std::vector<Queued>      g_next;
	std::vector<Queued>      g_current;
	std::vector<QueuedImage> g_stagingImages;
	std::vector<QueuedImage> g_nextImages;
	std::vector<QueuedImage> g_currentImages;
	bool                     g_batchedMode = false;

	unsigned g_frameId = 0;
	unsigned g_drawnFrameId = 0;

	std::atomic<bool> g_registered{ false };
	std::atomic<bool> g_failed{ false };
	std::atomic<bool> g_reportedFailure{ false };

	std::wstring g_logFont;
	bool         g_logRtl = false;
	bool         g_loggedDrawOnce = false;

	// ---- D3D11 ------------------------------------------------------------
	ID3D11Device          *g_device = nullptr;
	ID3D11DeviceContext   *g_context = nullptr;
	ID3D11VertexShader    *g_vs = nullptr;
	ID3D11PixelShader     *g_ps = nullptr;
	ID3D11Buffer          *g_cbuffer = nullptr;
	ID3D11SamplerState    *g_sampler = nullptr;
	ID3D11BlendState      *g_blend = nullptr;
	ID3D11RasterizerState *g_raster = nullptr;

	// ---- text & image rasterisation ---------------------------------------
	ID2D1Factory          *g_d2d = nullptr;
	IDWriteFactory        *g_dwrite = nullptr;
	IWICImagingFactory    *g_wic = nullptr;

	struct Cached
	{
		ID3D11ShaderResourceView *srv = nullptr;
		int      w = 0;
		int      h = 0;
		float    padX = 0.0f;
		float    padY = 0.0f;
		uint64_t lastUsed = 0;
	};

	struct CacheKey
	{
		std::string  text;
		std::wstring family;
		int          px = 0;
		unsigned int colour = 0;
		int          maxWidthPx = 0;
		bool         bold = false;
		bool         rtl = false;

		bool operator<(const CacheKey &o) const
		{
			if (rtl != o.rtl) return rtl < o.rtl;
			if (bold != o.bold) return bold < o.bold;
			if (maxWidthPx != o.maxWidthPx) return maxWidthPx < o.maxWidthPx;
			if (px != o.px) return px < o.px;
			if (colour != o.colour) return colour < o.colour;
			if (family != o.family) return family < o.family;
			return text < o.text;
		}
	};

	struct CachedImage
	{
		ID3D11ShaderResourceView *srv = nullptr;
		int                w = 0;
		int                h = 0;
		unsigned long long stamp = 0;
		uint64_t           lastUsed = 0;
		bool               failed = false;
	};

	std::map<CacheKey, Cached>          g_cache;
	std::map<std::wstring, CachedImage> g_imageCache;
	uint64_t                            g_presentSerial = 0;
	std::set<std::string>               g_seenWarnings;

	void ReleaseCache()
	{
		for (auto &kv : g_cache)
		{
			if (kv.second.srv)
			{
				kv.second.srv->Release();
				kv.second.srv = nullptr;
			}
		}
		g_cache.clear();
	}

	void ReleaseImageCache()
	{
		for (auto &kv : g_imageCache)
		{
			if (kv.second.srv)
			{
				kv.second.srv->Release();
				kv.second.srv = nullptr;
			}
		}
		g_imageCache.clear();
	}

	void ReleaseD3DObjects()
	{
		ReleaseCache();
		ReleaseImageCache();
		if (g_raster)  { g_raster->Release();  g_raster = nullptr; }
		if (g_blend)   { g_blend->Release();   g_blend = nullptr; }
		if (g_sampler) { g_sampler->Release(); g_sampler = nullptr; }
		if (g_cbuffer) { g_cbuffer->Release(); g_cbuffer = nullptr; }
		if (g_ps)      { g_ps->Release();      g_ps = nullptr; }
		if (g_vs)      { g_vs->Release();      g_vs = nullptr; }
		if (g_context) { g_context->Release(); g_context = nullptr; }
		if (g_device)  { g_device->Release();  g_device = nullptr; }
	}

	void ReleaseTextObjects()
	{
		if (g_wic)    { g_wic->Release();    g_wic = nullptr; }
		if (g_dwrite) { g_dwrite->Release(); g_dwrite = nullptr; }
		if (g_d2d)    { g_d2d->Release();    g_d2d = nullptr; }
	}

	void Fail(const char *what, HRESULT hr)
	{
		g_failed.store(true, std::memory_order_release);
		bool expected = false;
		if (g_reportedFailure.compare_exchange_strong(expected, true, std::memory_order_acq_rel))
		{
			Trace("GtaUniText: %s failed (0x%08X) - overlay falling back to native renderer",
				what, static_cast<unsigned>(hr));
		}
	}

	void WarnOnce(const char *tag, HRESULT hr, const char *detail)
	{
		if (!tag)
			return;

		{
			std::lock_guard<std::mutex> lock(g_warnMutex);
			if (g_seenWarnings.size() >= MAX_WARN_TAGS && g_seenWarnings.find(tag) == g_seenWarnings.end())
				return;
			if (!g_seenWarnings.insert(tag).second)
				return;
		}

		Trace("GtaUniText: %s failed (0x%08X)%s%s", tag, static_cast<unsigned>(hr),
			detail ? " - " : "", detail ? detail : "");
	}

	void EvictCacheIfNeeded()
	{
		if (g_cache.size() < MAX_CACHE_ENTRIES)
			return;

		auto oldest = g_cache.end();
		for (auto it = g_cache.begin(); it != g_cache.end(); ++it)
		{
			if (it->second.lastUsed < g_presentSerial)
			{
				if (oldest == g_cache.end() || it->second.lastUsed < oldest->second.lastUsed)
					oldest = it;
			}
		}

		if (oldest != g_cache.end())
		{
			if (oldest->second.srv) oldest->second.srv->Release();
			g_cache.erase(oldest);
			return;
		}

		if (g_cache.size() >= HARD_MAX_CACHE_ENTRIES)
		{
			oldest = g_cache.begin();
			for (auto it = g_cache.begin(); it != g_cache.end(); ++it)
			{
				if (it->second.lastUsed < oldest->second.lastUsed)
					oldest = it;
			}
			if (oldest->second.srv) oldest->second.srv->Release();
			g_cache.erase(oldest);
		}
	}

	void EvictImageCacheIfNeeded()
	{
		if (g_imageCache.size() < MAX_IMAGE_CACHE)
			return;

		auto oldest = g_imageCache.begin();
		for (auto it = g_imageCache.begin(); it != g_imageCache.end(); ++it)
		{
			if (it->second.lastUsed < oldest->second.lastUsed)
				oldest = it;
		}
		if (oldest->second.srv) oldest->second.srv->Release();
		g_imageCache.erase(oldest);
	}

	unsigned long long FileStamp(const std::wstring &path)
	{
		WIN32_FILE_ATTRIBUTE_DATA data;
		if (!GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &data))
			return 0;
		unsigned long long t = (static_cast<unsigned long long>(data.ftLastWriteTime.dwHighDateTime) << 32) |
			data.ftLastWriteTime.dwLowDateTime;
		unsigned long long s = (static_cast<unsigned long long>(data.nFileSizeHigh) << 32) |
			data.nFileSizeLow;
		return t ^ (s * 1315423911ULL);
	}

	bool InitD3D(IDXGISwapChain *swap)
	{
		ID3D11Device *swapDevice = nullptr;
		HRESULT hr = swap->GetDevice(__uuidof(ID3D11Device), reinterpret_cast<void **>(&swapDevice));
		if (FAILED(hr) || !swapDevice)
		{
			Fail("GetDevice", hr);
			return false;
		}

		if (g_device == swapDevice)
		{
			swapDevice->Release();
			const HRESULT reason = g_device->GetDeviceRemovedReason();
			if (reason != S_OK)
			{
				WarnOnce("DeviceRemoved", reason, "skipping frame until device resets");
				return false;
			}
			return true;
		}

		if (g_device)
		{
			Trace("GtaUniText: D3D11 device changed - rebuilding pipeline and cache");
			ReleaseD3DObjects();
		}

		g_device = swapDevice;
		g_device->GetImmediateContext(&g_context);
		if (!g_context)
		{
			ReleaseD3DObjects();
			Fail("GetImmediateContext", E_FAIL);
			return false;
		}

		ID3DBlob *blob = nullptr;
		ID3DBlob *errorBlob = nullptr;
		const size_t srcLen = strlen(kShaderSource);

		hr = D3DCompile(kShaderSource, srcLen, nullptr, nullptr, nullptr,
			"VSMain", "vs_4_0", 0, 0, &blob, &errorBlob);
		if (FAILED(hr) || !blob)
		{
			if (errorBlob)
			{
				Trace("GtaUniText: vertex shader: %s", static_cast<const char *>(errorBlob->GetBufferPointer()));
				errorBlob->Release();
			}
			if (blob) blob->Release();
			ReleaseD3DObjects();
			Fail("D3DCompile(VS)", hr);
			return false;
		}
		if (errorBlob) { errorBlob->Release(); errorBlob = nullptr; }

		hr = g_device->CreateVertexShader(blob->GetBufferPointer(), blob->GetBufferSize(), nullptr, &g_vs);
		blob->Release();
		blob = nullptr;
		if (FAILED(hr) || !g_vs)
		{
			ReleaseD3DObjects();
			Fail("CreateVertexShader", hr);
			return false;
		}

		hr = D3DCompile(kShaderSource, srcLen, nullptr, nullptr, nullptr,
			"PSMain", "ps_4_0", 0, 0, &blob, &errorBlob);
		if (FAILED(hr) || !blob)
		{
			if (errorBlob)
			{
				Trace("GtaUniText: pixel shader: %s", static_cast<const char *>(errorBlob->GetBufferPointer()));
				errorBlob->Release();
			}
			if (blob) blob->Release();
			ReleaseD3DObjects();
			Fail("D3DCompile(PS)", hr);
			return false;
		}
		if (errorBlob) { errorBlob->Release(); errorBlob = nullptr; }

		hr = g_device->CreatePixelShader(blob->GetBufferPointer(), blob->GetBufferSize(), nullptr, &g_ps);
		blob->Release();
		blob = nullptr;
		if (FAILED(hr) || !g_ps)
		{
			ReleaseD3DObjects();
			Fail("CreatePixelShader", hr);
			return false;
		}

		D3D11_BUFFER_DESC cb;
		ZeroMemory(&cb, sizeof(cb));
		cb.ByteWidth = 32;
		cb.Usage = D3D11_USAGE_DYNAMIC;
		cb.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
		cb.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
		hr = g_device->CreateBuffer(&cb, nullptr, &g_cbuffer);
		if (FAILED(hr) || !g_cbuffer)
		{
			ReleaseD3DObjects();
			Fail("CreateBuffer(CB)", hr);
			return false;
		}

		D3D11_SAMPLER_DESC sd;
		ZeroMemory(&sd, sizeof(sd));
		sd.Filter = D3D11_FILTER_MIN_MAG_MIP_LINEAR;
		sd.AddressU = D3D11_TEXTURE_ADDRESS_CLAMP;
		sd.AddressV = D3D11_TEXTURE_ADDRESS_CLAMP;
		sd.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
		sd.MaxLOD = D3D11_FLOAT32_MAX;
		hr = g_device->CreateSamplerState(&sd, &g_sampler);
		if (FAILED(hr) || !g_sampler)
		{
			ReleaseD3DObjects();
			Fail("CreateSamplerState", hr);
			return false;
		}

		D3D11_BLEND_DESC bd;
		ZeroMemory(&bd, sizeof(bd));
		bd.RenderTarget[0].BlendEnable = TRUE;
		bd.RenderTarget[0].SrcBlend = D3D11_BLEND_ONE;
		bd.RenderTarget[0].DestBlend = D3D11_BLEND_INV_SRC_ALPHA;
		bd.RenderTarget[0].BlendOp = D3D11_BLEND_OP_ADD;
		bd.RenderTarget[0].SrcBlendAlpha = D3D11_BLEND_ONE;
		bd.RenderTarget[0].DestBlendAlpha = D3D11_BLEND_INV_SRC_ALPHA;
		bd.RenderTarget[0].BlendOpAlpha = D3D11_BLEND_OP_ADD;
		bd.RenderTarget[0].RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL;
		hr = g_device->CreateBlendState(&bd, &g_blend);
		if (FAILED(hr) || !g_blend)
		{
			ReleaseD3DObjects();
			Fail("CreateBlendState", hr);
			return false;
		}

		D3D11_RASTERIZER_DESC rd;
		ZeroMemory(&rd, sizeof(rd));
		rd.FillMode = D3D11_FILL_SOLID;
		rd.CullMode = D3D11_CULL_NONE;
		rd.DepthClipEnable = TRUE;
		rd.ScissorEnable = FALSE;
		hr = g_device->CreateRasterizerState(&rd, &g_raster);
		if (FAILED(hr) || !g_raster)
		{
			ReleaseD3DObjects();
			Fail("CreateRasterizerState", hr);
			return false;
		}

		Trace("GtaUniText: D3D11 pipeline ready");
		return true;
	}

	struct ThreadComGuard
	{
		bool owned = false;
		ThreadComGuard()
		{
			const HRESULT hr = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
			if (hr == S_OK || hr == S_FALSE)
			{
				owned = true;
			}
			else if (hr != RPC_E_CHANGED_MODE)
			{
				Trace("GtaUniText: CoInitializeEx on the render thread returned 0x%08X",
					static_cast<unsigned>(hr));
			}
		}
		~ThreadComGuard()
		{
			if (owned) CoUninitialize();
		}
	};

	bool InitText()
	{
		if (!g_d2d)
		{
			HRESULT hr = D2D1CreateFactory(D2D1_FACTORY_TYPE_MULTI_THREADED, &g_d2d);
			if (FAILED(hr) || !g_d2d)
			{
				Fail("D2D1CreateFactory", hr);
				return false;
			}
		}

		if (!g_dwrite)
		{
			HRESULT hr = DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory),
				reinterpret_cast<IUnknown **>(&g_dwrite));
			if (FAILED(hr) || !g_dwrite)
			{
				Fail("DWriteCreateFactory", hr);
				return false;
			}
		}

		if (!g_wic)
		{
			static thread_local ThreadComGuard s_com;
			(void)s_com;

			HRESULT hr = CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER,
				__uuidof(IWICImagingFactory), reinterpret_cast<void **>(&g_wic));
			if (FAILED(hr) || !g_wic)
			{
				Fail("CoCreateInstance(WIC)", hr);
				return false;
			}
		}

		return true;
	}

	const Cached *GetOrCreate(const Queued &q, const std::wstring &family, bool rtl,
		int screenW, int screenH, float padYFrac)
	{
		const float rawPx = q.scale * SCALE_TO_PX * static_cast<float>(screenH) + 0.5f;
		if (!std::isfinite(rawPx))
			return nullptr;

		const float clampedPx = (std::max)(MIN_PX, (std::min)(MAX_PX, rawPx));

		CacheKey key;
		key.text = q.text;
		key.family = family;
		key.px = static_cast<int>(clampedPx);
		key.colour = (static_cast<unsigned>(q.r) << 24) |
		             (static_cast<unsigned>(q.g) << 16) |
		             (static_cast<unsigned>(q.b) << 8)  |
		              static_cast<unsigned>(q.a);
		key.maxWidthPx = q.maxWidth > 0.0f ? static_cast<int>(q.maxWidth * static_cast<float>(screenW) + 0.5f) : 0;
		if (q.maxWidth > 0.0f && key.maxWidthPx < 8) key.maxWidthPx = 8;
		key.bold = q.bold;
		key.rtl = rtl;

		auto found = g_cache.find(key);
		if (found != g_cache.end())
		{
			found->second.lastUsed = g_presentSerial;
			return &found->second;
		}

		const std::wstring wideText = WidenUtf8(q.text.c_str());
		if (wideText.empty())
			return nullptr;

		EvictCacheIfNeeded();

		const wchar_t *familyName = family.empty() ? L"Segoe UI" : family.c_str();

		IDWriteTextFormat *format = nullptr;
		HRESULT hr = g_dwrite->CreateTextFormat(familyName, nullptr,
			key.bold ? DWRITE_FONT_WEIGHT_BOLD : DWRITE_FONT_WEIGHT_NORMAL,
			DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
			static_cast<float>(key.px), L"", &format);
		if (FAILED(hr) || !format)
		{
			char detail[128];
			_snprintf_s(detail, sizeof(detail), _TRUNCATE, "font family '%ls' not available?", familyName);
			WarnOnce("CreateTextFormat", hr, detail);
			return nullptr;
		}

		format->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
		format->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_NEAR);
		format->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);

		const float initialMaxW = key.maxWidthPx > 0 ? static_cast<float>(key.maxWidthPx) : static_cast<float>(screenW);

		IDWriteTextLayout *layout = nullptr;
		hr = g_dwrite->CreateTextLayout(wideText.c_str(), static_cast<UINT32>(wideText.size()), format,
			initialMaxW, static_cast<float>(screenH), &layout);
		if (FAILED(hr) || !layout)
		{
			format->Release();
			WarnOnce("CreateTextLayout", hr, nullptr);
			return nullptr;
		}

		if (key.maxWidthPx > 0)
		{
			DWRITE_TRIMMING trimming = {};
			trimming.granularity = DWRITE_TRIMMING_GRANULARITY_CHARACTER;
			IDWriteInlineObject *ellipsis = nullptr;
			if (SUCCEEDED(g_dwrite->CreateEllipsisTrimmingSign(format, &ellipsis)) && ellipsis)
			{
				layout->SetTrimming(&trimming, ellipsis);
				ellipsis->Release();
			}
			else
			{
				layout->SetTrimming(&trimming, nullptr);
			}
		}

		format->Release();

		if (rtl)
			layout->SetReadingDirection(DWRITE_READING_DIRECTION_RIGHT_TO_LEFT);

		DWRITE_TEXT_METRICS metrics;
		if (FAILED(layout->GetMetrics(&metrics)) ||
			!std::isfinite(metrics.widthIncludingTrailingWhitespace) ||
			!std::isfinite(metrics.height))
		{
			layout->Release();
			return nullptr;
		}

		float textW = std::ceil(metrics.widthIncludingTrailingWhitespace) + 1.0f;
		if (key.maxWidthPx > 0 && textW > static_cast<float>(key.maxWidthPx))
			textW = static_cast<float>(key.maxWidthPx);

		if (textW > 0.0f && std::isfinite(textW))
		{
			layout->SetMaxWidth(textW);
			if (FAILED(layout->GetMetrics(&metrics)) ||
				!std::isfinite(metrics.widthIncludingTrailingWhitespace) ||
				!std::isfinite(metrics.height))
			{
				layout->Release();
				return nullptr;
			}
		}

		const float padX = PAD_X;
		const float padY = static_cast<float>(key.px) * padYFrac;

		float drawnW = std::ceil(metrics.widthIncludingTrailingWhitespace);
		if (key.maxWidthPx > 0 && drawnW > static_cast<float>(key.maxWidthPx))
			drawnW = static_cast<float>(key.maxWidthPx);

		const float rawW = std::ceil(drawnW + padX * 2.0f);
		const float rawH = std::ceil(metrics.height + padY * 2.0f);
		if (!std::isfinite(rawW) || !std::isfinite(rawH) ||
			rawW <= 0.0f || rawH <= 0.0f || rawW > 4096.0f || rawH > 1024.0f)
		{
			WarnOnce("layout size", E_FAIL, "string too large or invalid to rasterise");
			layout->Release();
			return nullptr;
		}

		const int w = static_cast<int>(rawW);
		const int h = static_cast<int>(rawH);

		IWICBitmap *bitmap = nullptr;
		hr = g_wic->CreateBitmap(static_cast<UINT>(w), static_cast<UINT>(h),
			GUID_WICPixelFormat32bppPBGRA, WICBitmapCacheOnLoad, &bitmap);
		if (FAILED(hr) || !bitmap)
		{
			WarnOnce("CreateBitmap", hr, nullptr);
			layout->Release();
			return nullptr;
		}

		ID2D1RenderTarget *rt = nullptr;
		D2D1_RENDER_TARGET_PROPERTIES props = D2D1::RenderTargetProperties(
			D2D1_RENDER_TARGET_TYPE_SOFTWARE,
			D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED),
			96.0f, 96.0f);

		hr = g_d2d->CreateWicBitmapRenderTarget(bitmap, props, &rt);
		if (FAILED(hr) || !rt)
		{
			WarnOnce("CreateWicBitmapRenderTarget", hr, nullptr);
			bitmap->Release();
			layout->Release();
			return nullptr;
		}

		ID2D1SolidColorBrush *brush = nullptr;
		const float a = static_cast<float>(q.a) / 255.0f;
		hr = rt->CreateSolidColorBrush(
			D2D1::ColorF(static_cast<float>(q.r) / 255.0f,
			             static_cast<float>(q.g) / 255.0f,
			             static_cast<float>(q.b) / 255.0f, a), &brush);
		if (FAILED(hr) || !brush)
		{
			rt->Release();
			bitmap->Release();
			layout->Release();
			return nullptr;
		}

		rt->BeginDraw();
		rt->Clear(D2D1::ColorF(0, 0.0f));
		rt->DrawTextLayout(D2D1::Point2F(padX, padY), layout, brush, D2D1_DRAW_TEXT_OPTIONS_NONE);
		hr = rt->EndDraw();

		if (FAILED(hr))
		{
			WarnOnce("EndDraw", hr, nullptr);
			brush->Release();
			rt->Release();
			bitmap->Release();
			layout->Release();
			return nullptr;
		}

		ID3D11ShaderResourceView *srv = nullptr;
		IWICBitmapLock *lock = nullptr;
		WICRect rc = { 0, 0, w, h };

		if (SUCCEEDED(bitmap->Lock(&rc, WICBitmapLockRead, &lock)) && lock)
		{
			UINT stride = 0;
			UINT size = 0;
			BYTE *pixels = nullptr;

			if (SUCCEEDED(lock->GetStride(&stride)) &&
				SUCCEEDED(lock->GetDataPointer(&size, &pixels)) && pixels)
			{
				D3D11_TEXTURE2D_DESC td;
				ZeroMemory(&td, sizeof(td));
				td.Width = static_cast<UINT>(w);
				td.Height = static_cast<UINT>(h);
				td.MipLevels = 1;
				td.ArraySize = 1;
				td.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
				td.SampleDesc.Count = 1;
				td.Usage = D3D11_USAGE_DEFAULT;
				td.BindFlags = D3D11_BIND_SHADER_RESOURCE;

				D3D11_SUBRESOURCE_DATA init;
				ZeroMemory(&init, sizeof(init));
				init.pSysMem = pixels;
				init.SysMemPitch = stride;

				ID3D11Texture2D *tex = nullptr;
				if (SUCCEEDED(g_device->CreateTexture2D(&td, &init, &tex)) && tex)
				{
					if (FAILED(g_device->CreateShaderResourceView(tex, nullptr, &srv)))
						srv = nullptr;
					tex->Release();
				}
			}
			lock->Release();
		}

		brush->Release();
		rt->Release();
		bitmap->Release();
		layout->Release();

		if (!srv)
		{
			WarnOnce("texture upload", E_FAIL, nullptr);
			return nullptr;
		}

		Cached entry;
		entry.srv = srv;
		entry.w = w;
		entry.h = h;
		entry.padX = padX;
		entry.padY = padY;
		entry.lastUsed = g_presentSerial;

		auto ins = g_cache.insert(std::make_pair(std::move(key), entry));
		if (!ins.second)
		{
			srv->Release();
			ins.first->second.lastUsed = g_presentSerial;
		}
		return &ins.first->second;
	}

	const CachedImage *GetOrCreateImage(const std::wstring &path)
	{
		unsigned long long stamp = FileStamp(path);
		if (stamp == 0)
			return nullptr;

		auto found = g_imageCache.find(path);
		if (found != g_imageCache.end() && found->second.stamp == stamp)
		{
			found->second.lastUsed = g_presentSerial;
			return found->second.failed ? nullptr : &found->second;
		}
		if (found != g_imageCache.end())
		{
			if (found->second.srv) found->second.srv->Release();
			g_imageCache.erase(found);
		}
		EvictImageCacheIfNeeded();

		CachedImage entry;
		entry.stamp = stamp;
		entry.lastUsed = g_presentSerial;
		entry.failed = true;

		if (!g_wic || !g_device)
			return nullptr;

		IWICBitmapDecoder *decoder = nullptr;
		IWICBitmapFrameDecode *frame = nullptr;
		IWICFormatConverter *conv = nullptr;
		HRESULT hr = g_wic->CreateDecoderFromFilename(path.c_str(), nullptr, GENERIC_READ,
			WICDecodeMetadataCacheOnDemand, &decoder);
		if (SUCCEEDED(hr) && decoder)
			hr = decoder->GetFrame(0, &frame);
		if (SUCCEEDED(hr) && frame)
			hr = g_wic->CreateFormatConverter(&conv);
		if (SUCCEEDED(hr) && conv)
			hr = conv->Initialize(frame, GUID_WICPixelFormat32bppPBGRA,
				WICBitmapDitherTypeNone, nullptr, 0.0, WICBitmapPaletteTypeCustom);

		UINT w = 0, h = 0;
		if (SUCCEEDED(hr) && conv)
			hr = conv->GetSize(&w, &h);

		if (SUCCEEDED(hr) && w > 0 && h > 0 && w <= 4096 && h <= 4096)
		{
			UINT stride = w * 4;
			std::vector<BYTE> pixels(static_cast<size_t>(stride) * h);
			hr = conv->CopyPixels(nullptr, stride, static_cast<UINT>(pixels.size()), pixels.data());
			if (SUCCEEDED(hr))
			{
				D3D11_TEXTURE2D_DESC td;
				ZeroMemory(&td, sizeof(td));
				td.Width = w;
				td.Height = h;
				td.MipLevels = 1;
				td.ArraySize = 1;
				td.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
				td.SampleDesc.Count = 1;
				td.Usage = D3D11_USAGE_DEFAULT;
				td.BindFlags = D3D11_BIND_SHADER_RESOURCE;

				D3D11_SUBRESOURCE_DATA init;
				ZeroMemory(&init, sizeof(init));
				init.pSysMem = pixels.data();
				init.SysMemPitch = stride;

				ID3D11Texture2D *tex = nullptr;
				if (SUCCEEDED(g_device->CreateTexture2D(&td, &init, &tex)) && tex)
				{
					if (SUCCEEDED(g_device->CreateShaderResourceView(tex, nullptr, &entry.srv)) && entry.srv)
					{
						entry.w = static_cast<int>(w);
						entry.h = static_cast<int>(h);
						entry.failed = false;
					}
					tex->Release();
				}
			}
		}

		if (conv) conv->Release();
		if (frame) frame->Release();
		if (decoder) decoder->Release();

		CachedImage &stored = g_imageCache[path];
		stored = entry;
		return stored.failed ? nullptr : &stored;
	}

	void DrawQuad(float nx, float ny, float nw, float nh, ID3D11ShaderResourceView *srv,
		float r, float g, float b, float a)
	{
		struct
		{
			float rect[4];
			float colour[4];
		} params;

		params.rect[0] = nx;
		params.rect[1] = ny;
		params.rect[2] = nw;
		params.rect[3] = nh;
		params.colour[0] = r;
		params.colour[1] = g;
		params.colour[2] = b;
		params.colour[3] = a;

		D3D11_MAPPED_SUBRESOURCE mapped;
		if (SUCCEEDED(g_context->Map(g_cbuffer, 0, D3D11_MAP_WRITE_DISCARD, 0, &mapped)) && mapped.pData)
		{
			memcpy(mapped.pData, &params, sizeof(params));
			g_context->Unmap(g_cbuffer, 0);
		}
		else
		{
			return;
		}

		g_context->PSSetShaderResources(0, 1, &srv);
		g_context->Draw(6, 0);
	}

	struct PipelineState
	{
		ID3D11RenderTargetView   *rtv[D3D11_SIMULTANEOUS_RENDER_TARGET_COUNT];
		ID3D11DepthStencilView   *dsv;
		ID3D11BlendState         *blend;
		float                     blendFactor[4];
		UINT                      sampleMask;
		ID3D11RasterizerState    *raster;
		UINT                      viewportCount;
		D3D11_VIEWPORT            viewport[D3D11_VIEWPORT_AND_SCISSORRECT_OBJECT_COUNT_PER_PIPELINE];
		UINT                      scissorCount;
		D3D11_RECT                scissor[D3D11_VIEWPORT_AND_SCISSORRECT_OBJECT_COUNT_PER_PIPELINE];
		ID3D11VertexShader       *vs;
		ID3D11PixelShader        *ps;
		ID3D11InputLayout        *inputLayout;
		D3D11_PRIMITIVE_TOPOLOGY  topology;
		ID3D11Buffer             *vsConstant;
		ID3D11Buffer             *psConstant;
		ID3D11SamplerState       *psSampler;
		ID3D11ShaderResourceView *psResource;
	};

	void SavePipelineState(PipelineState &s)
	{
		ZeroMemory(&s, sizeof(s));
		g_context->OMGetRenderTargets(D3D11_SIMULTANEOUS_RENDER_TARGET_COUNT, s.rtv, &s.dsv);
		g_context->OMGetBlendState(&s.blend, s.blendFactor, &s.sampleMask);
		g_context->RSGetState(&s.raster);
		s.viewportCount = D3D11_VIEWPORT_AND_SCISSORRECT_OBJECT_COUNT_PER_PIPELINE;
		g_context->RSGetViewports(&s.viewportCount, s.viewport);
		s.scissorCount = D3D11_VIEWPORT_AND_SCISSORRECT_OBJECT_COUNT_PER_PIPELINE;
		g_context->RSGetScissorRects(&s.scissorCount, s.scissor);
		g_context->VSGetShader(&s.vs, nullptr, nullptr);
		g_context->PSGetShader(&s.ps, nullptr, nullptr);
		g_context->IAGetInputLayout(&s.inputLayout);
		g_context->IAGetPrimitiveTopology(&s.topology);
		g_context->VSGetConstantBuffers(0, 1, &s.vsConstant);
		g_context->PSGetConstantBuffers(0, 1, &s.psConstant);
		g_context->PSGetSamplers(0, 1, &s.psSampler);
		g_context->PSGetShaderResources(0, 1, &s.psResource);
	}

	void RestorePipelineState(PipelineState &s)
	{
		g_context->OMSetRenderTargets(D3D11_SIMULTANEOUS_RENDER_TARGET_COUNT, s.rtv, s.dsv);
		g_context->OMSetBlendState(s.blend, s.blendFactor, s.sampleMask);
		g_context->RSSetState(s.raster);
		if (s.viewportCount > 0) g_context->RSSetViewports(s.viewportCount, s.viewport);
		if (s.scissorCount > 0) g_context->RSSetScissorRects(s.scissorCount, s.scissor);
		g_context->VSSetShader(s.vs, nullptr, 0);
		g_context->PSSetShader(s.ps, nullptr, 0);
		g_context->IASetInputLayout(s.inputLayout);
		g_context->IASetPrimitiveTopology(s.topology);
		g_context->VSSetConstantBuffers(0, 1, &s.vsConstant);
		g_context->PSSetConstantBuffers(0, 1, &s.psConstant);
		g_context->PSSetSamplers(0, 1, &s.psSampler);
		g_context->PSSetShaderResources(0, 1, &s.psResource);

		for (int i = 0; i < D3D11_SIMULTANEOUS_RENDER_TARGET_COUNT; ++i)
		{
			if (s.rtv[i]) s.rtv[i]->Release();
		}
		if (s.dsv)         s.dsv->Release();
		if (s.blend)       s.blend->Release();
		if (s.raster)      s.raster->Release();
		if (s.vs)          s.vs->Release();
		if (s.ps)          s.ps->Release();
		if (s.inputLayout) s.inputLayout->Release();
		if (s.vsConstant)  s.vsConstant->Release();
		if (s.psConstant)  s.psConstant->Release();
		if (s.psSampler)   s.psSampler->Release();
		if (s.psResource)  s.psResource->Release();
	}
}

namespace GtaUniText
{
	bool Failed()
	{
		return g_failed.load(std::memory_order_acquire);
	}

	void Register()
	{
		bool expected = false;
		if (!g_registered.compare_exchange_strong(expected, true, std::memory_order_acq_rel))
			return;

		g_failed.store(false, std::memory_order_release);
		g_reportedFailure.store(false, std::memory_order_release);
		presentCallbackRegister(OnPresent);
		Trace("GtaUniText: present callback registered");
	}

	void Unregister(bool processExit)
	{
		if (!g_registered.load(std::memory_order_acquire))
			return;

		presentCallbackUnregister(OnPresent);

		if (processExit)
		{
			g_registered.store(false, std::memory_order_release);
			return;
		}

		std::lock_guard<std::mutex> renderLock(g_renderMutex);
		g_registered.store(false, std::memory_order_release);
		ReleaseD3DObjects();
		ReleaseTextObjects();

		{
			std::lock_guard<std::mutex> qLock(g_queueMutex);
			g_staging.clear();
			g_next.clear();
			g_current.clear();
			g_stagingImages.clear();
			g_nextImages.clear();
			g_currentImages.clear();
			g_frameId = 0;
			g_drawnFrameId = 0;
			g_batchedMode = false;
		}

		{
			std::lock_guard<std::mutex> wLock(g_warnMutex);
			g_seenWarnings.clear();
		}

		g_logFont.clear();
		g_logRtl = false;
		g_loggedDrawOnce = false;
	}

	void BeginFrame()
	{
		std::lock_guard<std::mutex> lock(g_queueMutex);
		if (g_batchedMode)
		{
			g_staging.clear();
			g_stagingImages.clear();
		}
		else
		{
			g_next.clear();
			g_nextImages.clear();
			++g_frameId;
		}
	}

	void AddText(const std::string &utf8, float x, float y, float scale,
		const int col[4], int align, float maxWidth, bool bold)
	{
		if (g_failed.load(std::memory_order_acquire) || utf8.empty() || !col)
			return;
		if (!std::isfinite(x) || !std::isfinite(y) || !std::isfinite(scale) || scale <= 0.0f)
			return;

		Queued q;
		q.text = utf8;
		q.x = x;
		q.y = y;
		q.scale = scale;
		q.r = ClampByte(col[0]);
		q.g = ClampByte(col[1]);
		q.b = ClampByte(col[2]);
		q.a = ClampByte(col[3]);
		q.align = align;
		q.maxWidth = std::isfinite(maxWidth) && maxWidth > 0.0f ? maxWidth : 0.0f;
		q.bold = bold;

		std::lock_guard<std::mutex> lock(g_queueMutex);
		std::vector<Queued> &target = g_batchedMode ? g_staging : g_next;
		if (target.size() >= MAX_QUEUE_ENTRIES)
		{
			WarnOnce("AddText queue cap", E_FAIL, "exceeded MAX_QUEUE_ENTRIES (1024)");
			return;
		}
		target.push_back(std::move(q));
	}

	void AddImage(const std::wstring &path, float x, float y, float w, float h, int alpha)
	{
		if (g_failed.load(std::memory_order_acquire) || path.empty())
			return;
		if (!std::isfinite(x) || !std::isfinite(y) || !std::isfinite(w) || !std::isfinite(h) || w <= 0.0f || h <= 0.0f)
			return;

		QueuedImage img;
		img.path = path;
		img.x = x;
		img.y = y;
		img.w = w;
		img.h = h;
		img.alpha = ClampByte(alpha);

		std::lock_guard<std::mutex> lock(g_queueMutex);
		std::vector<QueuedImage> &target = g_batchedMode ? g_stagingImages : g_nextImages;
		if (target.size() >= MAX_IMAGE_QUEUE)
			return;
		target.push_back(std::move(img));
	}

	void EndFrame()
	{
		std::lock_guard<std::mutex> lock(g_queueMutex);
		if (g_batchedMode)
		{
			g_next.swap(g_staging);
			g_staging.clear();
			g_nextImages.swap(g_stagingImages);
			g_stagingImages.clear();
			++g_frameId;
		}
		else
		{
			g_batchedMode = true;
		}
	}

	void OnPresent(void *swapChain)
	{
		std::lock_guard<std::mutex> renderLock(g_renderMutex);
		if (!g_registered.load(std::memory_order_acquire) ||
			g_failed.load(std::memory_order_acquire) || !swapChain)
		{
			return;
		}

		{
			std::lock_guard<std::mutex> lock(g_queueMutex);
			if (g_drawnFrameId != g_frameId)
			{
				g_current.swap(g_next);
				g_next.clear();
				g_currentImages.swap(g_nextImages);
				g_nextImages.clear();
				g_drawnFrameId = g_frameId;
			}
		}

		if (g_current.empty() && g_currentImages.empty())
			return;

		IDXGISwapChain *swap = static_cast<IDXGISwapChain *>(swapChain);
		if (!InitD3D(swap))
			return;
		if (!InitText())
			return;

		std::wstring family;
		bool rtl = false;
		{
			std::lock_guard<std::mutex> lock(g_configMutex);
			family = g_fontFamily;
			rtl = g_rtl;
		}

		// Per-Present backbuffer RTV so ResizeBuffers succeeds on Alt+Tab / resolution switch.
		ID3D11Texture2D *back = nullptr;
		if (FAILED(swap->GetBuffer(0, __uuidof(ID3D11Texture2D), reinterpret_cast<void **>(&back))) || !back)
			return;

		D3D11_TEXTURE2D_DESC bd;
		back->GetDesc(&bd);
		if (bd.Width == 0 || bd.Height == 0)
		{
			back->Release();
			return;
		}

		ID3D11RenderTargetView *rtv = nullptr;
		if (FAILED(g_device->CreateRenderTargetView(back, nullptr, &rtv)) || !rtv)
		{
			back->Release();
			return;
		}

		const int screenW = static_cast<int>(bd.Width);
		const int screenH = static_cast<int>(bd.Height);
		const float bufW = static_cast<float>(screenW);
		const float bufH = static_cast<float>(screenH);

		++g_presentSerial;

		PipelineState saved;
		SavePipelineState(saved);

		const float clear[4] = { 0, 0, 0, 0 };
		g_context->OMSetRenderTargets(1, &rtv, nullptr);
		g_context->OMSetBlendState(g_blend, clear, 0xFFFFFFFF);
		g_context->RSSetState(g_raster);

		D3D11_VIEWPORT vp;
		vp.TopLeftX = 0.0f;
		vp.TopLeftY = 0.0f;
		vp.Width = bufW;
		vp.Height = bufH;
		vp.MinDepth = 0.0f;
		vp.MaxDepth = 1.0f;
		g_context->RSSetViewports(1, &vp);

		g_context->VSSetShader(g_vs, nullptr, 0);
		g_context->PSSetShader(g_ps, nullptr, 0);
		g_context->VSSetConstantBuffers(0, 1, &g_cbuffer);
		g_context->PSSetConstantBuffers(0, 1, &g_cbuffer);
		g_context->PSSetSamplers(0, 1, &g_sampler);
		g_context->IASetInputLayout(nullptr);
		g_context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);

		// Draw preview images first so text overlays render cleanly above them.
		for (size_t i = 0; i < g_currentImages.size(); ++i)
		{
			const QueuedImage &img = g_currentImages[i];
			const CachedImage *entry = GetOrCreateImage(img.path);
			if (!entry || entry->w <= 0 || entry->h <= 0)
				continue;

			float boxW = img.w * bufW;
			float boxH = img.h * bufH;
			float srcAspect = static_cast<float>(entry->w) / static_cast<float>(entry->h);
			float boxAspect = boxW / boxH;

			float drawW = boxW;
			float drawH = boxH;
			if (srcAspect > boxAspect) drawH = boxW / srcAspect;
			else drawW = boxH * srcAspect;

			float wN = drawW / bufW;
			float hN = drawH / bufH;
			float left = img.x + (img.w - wN) * 0.5f;
			float top = img.y + (img.h - hN) * 0.5f;
			float nx = left * 2.0f - 1.0f;
			float ny = 1.0f - top * 2.0f;
			float a = static_cast<float>(img.alpha) / 255.0f;

			DrawQuad(nx, ny, wN * 2.0f, -hN * 2.0f, entry->srv, 1.0f, 1.0f, 1.0f, a);
		}

		for (size_t i = 0; i < g_current.size(); ++i)
		{
			const Queued &q = g_current[i];
			const Cached *entry = GetOrCreate(q, family, rtl, screenW, screenH, PAD_Y_FRAC);
			if (!entry)
				continue;

			const float wN = static_cast<float>(entry->w) / bufW;
			const float hN = static_cast<float>(entry->h) / bufH;

			float left = q.x - entry->padX / bufW;
			if (q.align == AlignRight)
				left = q.x - wN + entry->padX / bufW;
			else if (q.align == AlignCenter)
				left = q.x - wN * 0.5f;

			const float top = q.y - entry->padY / bufH;
			const float nx = left * 2.0f - 1.0f;
			const float ny = 1.0f - top * 2.0f;

			DrawQuad(nx, ny, wN * 2.0f, -hN * 2.0f, entry->srv, 1.0f, 1.0f, 1.0f, 1.0f);
		}

		RestorePipelineState(saved);

		if (!g_loggedDrawOnce || g_logFont != family || g_logRtl != rtl)
		{
			g_loggedDrawOnce = true;
			g_logFont = family;
			g_logRtl = rtl;
			Trace("GtaUniText: overlay drawing %d run(s), %d image(s), font '%ls', rtl %d",
				static_cast<int>(g_current.size()), static_cast<int>(g_currentImages.size()),
				family.c_str(), rtl ? 1 : 0);
		}

		rtv->Release();
		back->Release();
	}

	void SetFont(const wchar_t *family)
	{
		std::lock_guard<std::mutex> lock(g_configMutex);
		g_fontFamily = (family && *family) ? family : L"Segoe UI";
	}

	void SetRtl(bool rtl)
	{
		std::lock_guard<std::mutex> lock(g_configMutex);
		g_rtl = rtl;
	}

	void SetLogger(void (*logger)(const char *))
	{
		std::lock_guard<std::mutex> lock(g_configMutex);
		g_logger = logger;
	}
}
