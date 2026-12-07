/* Test-only DXGI backend. No game code. */
#include <windows.h>
static volatile LONG calls;
__declspec(dllexport) unsigned int WINAPI MenyooDX12CaptureInputV1(void) { return 3; }
__declspec(dllexport) unsigned int WINAPI FixtureCallCount(void) { return calls; }
__declspec(dllexport) HRESULT WINAPI CreateDXGIFactory1(const GUID *id, void **out) {
    wchar_t path[MAX_PATH];
    if (!GetSystemDirectoryW(path, MAX_PATH-16)) return E_FAIL;
    lstrcatW(path,L"\\dxgi.dll");
    HMODULE library=LoadLibraryW(path);
    if (!library) return E_FAIL;
    HRESULT (WINAPI *factory)(const GUID*,void**)=(void*)GetProcAddress(library,"CreateDXGIFactory1");
    InterlockedIncrement(&calls);
    return factory ? factory(id,out) : E_FAIL;
}
