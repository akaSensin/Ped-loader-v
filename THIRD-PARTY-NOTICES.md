# Third-party notices

PedLoader itself is licensed under the GNU General Public License v3.0 (`LICENSE`). Every component below is
compatible with that license. Nothing here is relicensed - each part keeps its own terms.

## CodeWalker / CodeWalker.Core

Used by `PedLoader.Install.exe` to create and edit RPF archives and to read `.ymt` metadata.

Copyright (c) 2017-2019 dexyfex
Copyright (c) 2015 Neodymium
Copyright (c) 2017 Cameron Berry

Licensed under the MIT License. The full notice is in `CodeWalker-master/Notice.txt`. MIT is
GPLv3-compatible, so CodeWalker.Core can be distributed alongside PedLoader.

## Language-Support-Kit (Arabic) / gtaunitext

`src/PedLoader.Asi/gtaunitext.h` and `gtaunitext.cpp` are the Language-Support-Kit (Arabic) engine,
included unmodified as shipped in `Language-Support-Kit[Arabic]/`. Credit to its author.

It is the only component that can draw Arabic in GTA V: DirectWrite performs the shaping and the Unicode
bidirectional ordering, the text is rasterised with Direct2D into a WIC bitmap, uploaded as a D3D11 texture
and drawn as a quad in a Present callback. GTA's own font contains no Arabic glyphs.

If you redistribute PedLoader, keep this notice and the kit's own README.

## SharpDX / SharpDX.Mathematics

Runtime dependencies of CodeWalker.Core used by the installer.
Licensed under the MIT License. https://github.com/sharpdx/SharpDX

## GTA V ScriptHook V SDK

The ASI is compiled against the ScriptHook V SDK by Alexander Blade.

The SDK is **not** included in this repository and must not be redistributed.
Download it from http://www.dev-c.com/gtav/scripthookv/

`src/PedLoader.Asi/keyboard.cpp` and `keyboard.h` are derived from the SDK's
NativeTrainer sample (Copyright (C) Alexander Blade 2015), as permitted by the
SDK's sample code terms. They do not contain any part of ScriptHookV.dll.

## Grand Theft Auto V

Grand Theft Auto V is a trademark of Take-Two Interactive. This project is not
affiliated with Rockstar Games or Take-Two. No game assets are distributed.
