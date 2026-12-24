/*
    Keyboard handler from the GTA V ScriptHook V SDK sample (NativeTrainer).
    Copyright (C) Alexander Blade 2015. See the SDK readme for terms.
*/

#pragma once

#include <windows.h>

void OnKeyboardMessage(DWORD key, WORD repeats, BYTE scanCode, BOOL isExtended, BOOL isWithAlt, BOOL wasDownBefore, BOOL isUpNow);

bool IsKeyDown(DWORD key);
bool IsKeyJustUp(DWORD key, bool exclusive = true);
void ResetKeyState(DWORD key);
