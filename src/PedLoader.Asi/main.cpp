#include "main.h"
#include "script.h"
#include "keyboard.h"
#include "TextDraw.h"

BOOL APIENTRY DllMain(HMODULE hInstance, DWORD reason, LPVOID lpReserved)
{
    switch (reason)
    {
    case DLL_PROCESS_ATTACH:
        DisableThreadLibraryCalls(hInstance);
        // The Arabic overlay needs its Present callback registered on attach.
        TextDraw::Register();
        scriptRegister(hInstance, ScriptMain);
        keyboardHandlerRegister(OnKeyboardMessage);
        break;
    case DLL_PROCESS_DETACH:
        scriptUnregister(hInstance);
        keyboardHandlerUnregister(OnKeyboardMessage);
        TextDraw::Unregister(lpReserved != nullptr);
        break;
    }

    return TRUE;
}
