# Arabic text for GTA V

A drop-in engine that lets any GTA V mod draw Arabic - which the game's own text
engine genuinely cannot do. It was written for **Cam Control**, where it renders
the Arabic language option, and it is packaged here so any other mod can pick it
up in a few minutes.

| File | What it is |
|---|---|
| [`gtaunitext.h`](./gtaunitext.h) | the public API - what you call |
| [`gtaunitext.cpp`](./gtaunitext.cpp) | the whole engine, single file, no dependencies on Cam Control |
| [`example_dropin.cpp`](./example_dropin.cpp) | a complete compiling example of adding Arabic to a mod |

`gtaunitext.cpp` is the **same code that runs in Cam Control v0.1**, with the
two host couplings removed (`Lang::*` and `Log::*` became the setters in the
header). It is not a rewrite, so the in-game behaviour is the tested one.

## Why this is shared

**For me, it is a premade system now.** Arabic took the most work of anything in
Cam Control - the shaping, the bidirectional ordering, the missing-BGRA trap and
the RTL bitmap trap. All of that is reusable from here on: adding Arabic to
another mod is now "copy these files, call four functions". I have no intention
of solving it twice.

**For everyone else, it is published so nobody solves it again.** GTA V has a
very large Arabic and MENA player base, and almost no mod supports Arabic. The
reason is not that it is impossible - it is that the game's text engine genuinely
cannot do it, so the sensible conclusion is "not doable" and the feature never
gets attempted at all. It *is* doable. This is the working proof, with both
silent failure modes written down so the next person does not lose a weekend to
them the way I did.

If you are adding Arabic to a mod: take [`gtaunitext.h`](./gtaunitext.h) and
[`gtaunitext.cpp`](./gtaunitext.cpp), follow the checklist in
[section 7](#7-checklist-for-porting-to-your-mod), and ship it. No credit is
needed - but if this saved you time, a link back helps the next Arabic modder
find it.

> Repo link: <!-- put your GitHub URL here when you publish this kit -->

---

## 1. Why the game cannot do this

Three separate problems, and all three must be solved:

1. **No glyphs.** GTA's font has no Arabic characters at all. Nothing to
   measure, nothing to draw.
2. **No shaping.** Arabic is cursive. The same letter has up to four forms
   (isolated, initial, medial, final) chosen by its neighbours, plus optional
   marks and mandatory ligatures (e.g. lam-alef). Strings are stored as
   **logical** characters; the renderer must convert them to **presentation
   forms**. The game does not.
3. **No right-to-left ordering.** The line runs right-to-left, and embedded
   numbers / Latin words run left-to-right *inside* it. This is the Unicode
   Bidirectional Algorithm. The game's engine is pure LTR.

DirectWrite solves all three. That is the entire justification for the overlay:
we are not reimplementing Arabic text, we are handing it to Windows, which has
done it properly for decades.

## 2. What the engine actually does

### 2.1 Layout - this is where RTL is handled

```cpp
IDWriteTextFormat *format = nullptr;
g_dwrite->CreateTextFormat(family, nullptr,
    DWRITE_FONT_WEIGHT_NORMAL, DWRITE_FONT_STYLE_NORMAL,
    DWRITE_FONT_STRETCH_NORMAL, (float)px, L"", &format);

format->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_LEADING);
format->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_NEAR);
format->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);

g_dwrite->CreateTextLayout(wtext, len, format, (float)screenW, (float)screenH, &layout);

if (rtl)
    layout->SetReadingDirection(DWRITE_READING_DIRECTION_RIGHT_TO_LEFT);
```

`SetReadingDirection` is what makes DirectWrite run the bidi algorithm and pick
the correct presentation forms. **You do not shape anything yourself.**

### 2.2 Rasterise - and the trap nobody guesses

Direct2D cannot be bound to GTA's D3D11 device: the game creates it **without
BGRA support**, so `ID2D1Factory::CreateDxgiSurfaceRenderTarget` fails. The way
around it is to rasterise in **software** into an ordinary WIC bitmap and upload
the pixels as a texture:

```cpp
g_wic->CreateBitmap(w, h, GUID_WICPixelFormat32bppPBGRA, WICBitmapCacheOnLoad, &bitmap);

D2D1_RENDER_TARGET_PROPERTIES props = D2D1::RenderTargetProperties(
    D2D1_RENDER_TARGET_TYPE_SOFTWARE,          // <- the important line
    D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED),
    96.0f, 96.0f);

g_d2d->CreateWicBitmapRenderTarget(bitmap, props, &rt);
rt->BeginDraw();
rt->Clear(D2D1::ColorF(0, 0.0f));              // transparent
rt->DrawTextLayout(D2D1::Point2F(padX, padY), layout, brush, D2D1_DRAW_TEXT_OPTIONS_NONE);
rt->EndDraw();
```

Then the WIC pixels go straight into a `DXGI_FORMAT_B8G8R8A8_UNORM` texture with
`D3D11_BIND_SHADER_RESOURCE`. Premultiplied alpha, so the blend state is
`ONE / INV_SRC_ALPHA`.

**Padding matters for Arabic.** Vowels and descenders sit well above and below
the nominal line, so the bitmap gets `PAD_Y = 0.42 * pixelSize` of headroom.
Without it, harakat get clipped.

### 2.3 Draw - one textured quad per string

Positions come from `SV_VertexID`, so there is no vertex buffer and no input
layout. One constant buffer carries the rect and the colour:

```cpp
struct { float rect[4]; float colour[4]; } params;   // b0
```

and the pixel shader is just:

```hlsl
float4 PSMain(VSOut i) : SV_TARGET { return gTex.Sample(gSamp, i.uv) * gColor; }
```

## 3. The two bugs that cost the most

### 3.1 The colour was never reaching the pixel shader

The constant buffer was bound like this:

```cpp
g_context->VSSetConstantBuffers(0, 1, &g_cbuffer);   // vertex shader can see it
```

In D3D11 constant-buffer slots are **per stage**. The vertex shader got the rect
and drew geometry correctly - so the draw call looked fine - but the pixel
shader's `gColor` read an **unbound** slot, which returns `(0,0,0,0)`. Multiply
the sampled text by zero and every glyph is fully transparent. The overlay
"succeeded" at drawing nothing.

```cpp
g_context->VSSetConstantBuffers(0, 1, &g_cbuffer);
g_context->PSSetConstantBuffers(0, 1, &g_cbuffer);   // <- the fix
```

Symptom: **no Arabic text at all**, with nothing in the log. If you copy this
engine and see nothing, check this first.

### 3.2 Arabic anchored itself off the bitmap - the RTL trap

The layout was created with the **screen** as its box:

```cpp
CreateTextLayout(text, len, format, (float)screenWidth /* 1920 */, (float)screenHeight, &layout);
```

with `DWRITE_TEXT_ALIGNMENT_LEADING`.

`LEADING` means "the leading edge of the text aligns with the leading edge of
the layout box" - and **which edge that is depends on the reading direction**:

| Direction | Leading edge | Text lands at | Bitmap is ~200 px wide |
|---|---|---|---|
| LTR | left | `x ≈ 0` | inside -> visible |
| **RTL (Arabic)** | **right** | **`x ≈ 1920`** | **far outside -> empty texture** |

A left-to-right line lands inside the bitmap and is fine; Arabic alone rendered
nothing. No API failed, so nothing was logged - it just silently rasterised an
empty bitmap.

The fix is to make the layout box exactly as wide as the text needs, so the
leading edge is at 0 in **both** directions:

```cpp
DWRITE_TEXT_METRICS metrics;
layout->GetMetrics(&metrics);                       // measure with the wide box

const float textW = ceilf(metrics.widthIncludingTrailingWhitespace) + 1.0f;
layout->SetMaxWidth(textW);                          // box == text
layout->GetMetrics(&metrics);                        // re-measure for the bitmap size

const int w = (int)ceilf(metrics.widthIncludingTrailingWhitespace + padX * 2.0f);
const int h = (int)ceilf(metrics.height + padY * 2.0f);
```

Plus `DWRITE_WORD_WRAPPING_NO_WRAP`, because a box this tight could otherwise
re-flow the line and re-anchor it.

**Never remove this step.** It is the entire difference between Arabic and an
empty texture, and it is the single most likely thing to be lost when the code
is ported.

### 3.3 Two more, less specific to Arabic

- **Rasterizer state.** The quad is drawn with a negative height to flip the
  image, which **reverses the triangle winding**. If the game left
  `CullMode = BACK` bound, the quads are culled; a stale scissor rect clips
  them. The engine creates its own state (`CullMode = NONE`, scissor off) and
  sets the viewport explicitly every frame.
- **Frame handshake.** Swapping the queue on every `Present` meant the second
  present between two script ticks drew an empty queue. The render thread now
  only takes a new frame when the script thread's tick counter changed,
  otherwise it redraws the previous one.

## 4. Choosing a font

`Arial` is used because it ships with Windows and carries full Arabic
(including shaping-relevant marks). DirectWrite substitutes a font that has the
glyphs if the requested family is missing, so a failure here degrades rather
than breaks - and `CreateTextFormat` reports it once through your logger.

```cpp
GtaUniText::SetFont(L"Arial");   // carries full Arabic
GtaUniText::SetRtl(true);
```

## 5. Threading, in one paragraph

`AddText` is called on the **script thread** (the same thread as natives) and
only appends to a queue. Everything else - DirectWrite, Direct2D, WIC, the D3D11
draw - happens on the **render thread**, inside the `Present` callback, where
natives must **not** be called. A mutex guards the queue and a frame counter
keeps the two in step. The texture cache is only touched by the render thread.

## 6. Verifying

```
GtaUniText: D3D11 pipeline ready
GtaUniText: overlay drawing 18 run(s), font 'Arial', rtl 1
```

`rtl 1` + `font 'Arial'` means the Arabic run was laid out, shaped, rasterised,
uploaded and drawn. If that line is there and you still see nothing, the bug is
in the quad position, not in the text pipeline. If the line is *absent*, the
draw was never reached at all.

## 7. Checklist for porting to your mod

1. Copy `gtaunitext.h` + `gtaunitext.cpp` in, add both to the `.vcxproj`.
2. Compile with **`/utf-8`**, link `d3d11 dxgi d2d1 dwrite windowscodecs d3dcompiler`.
3. `DllMain` attach: `SetFont(L"Arial")`, `SetRtl(true)`, `SetLogger(...)`,
   `Register()`. Detach: `Unregister(lpReserved != nullptr)`.
4. Once per frame: `BeginFrame()`, then your `AddText(...)` calls, then `EndFrame()` (publishes the frame atomically; omitting `EndFrame()` still works for legacy callers).
5. Replace your text draw with `AddText(utf8, x, y, scale, colour, align)`.
6. Keep a fallback path gated on `Failed()`, so a failed overlay still leaves a
   usable menu rather than nothing at all.
7. **Write the Arabic you actually want.** Use a native speaker or a good
   translator. Mechanical translation - especially for UI verbs like
   "Reset", "Select", "Back" - reads badly. See below.

## 8. Writing the translations

Beyond using real Arabic:

- **Latin words inside Arabic** (names like `CamControl.ini`, key names like
  `ENTER`, `NUM 5`) are handled by the bidi algorithm automatically. Leave them
  as-is inside the Arabic string; do not reverse them by hand.
- **Digits** appear as Western digits by default. Add `layout->SetLocaleName(L"ar")`
  if you want Arabic-Indic digits (`٠١٢٣`).
- **Names / technical tokens** are usually best left in Latin even in the
  Arabic string - that is normal practice, and bidi keeps their order correct.
- **Length**: Arabic UI strings are frequently ~20-30% shorter than English, but
  a single long word cannot be broken by the engine (no wrapping), so keep row
  labels short.
- **Reuse the English key.** Give the same English key one Arabic column; if a
  string is missing the engine falls back to English rather than showing
  nothing - see `Tr()` in Cam Control's `lang.cpp` for that pattern.

## 9. If you want a shared translation file instead of rebuilding

Cam Control reads `lang_<code>.txt` next to the `.asi`, one `English text=your
text` per line, and any line replaces the built-in translation:

```
Field Of View=زاوية الرؤية
```

That is the easiest way to review or fix Arabic without a compiler. The key must
match the English source string exactly. Nothing about it is Arabic-specific -
the same file exists for every language.
