#include "AuroraApo.h"

#include <audioenginebaseapo.h>

#include <atomic>
#include <cwchar>
#include <iterator>
#include <new>
#include <string>

namespace aurora {
std::atomic<LONG> g_apoObjectCount{0};
}

namespace {

std::atomic<LONG> g_lockCount{0};
HMODULE g_module = nullptr;
constexpr wchar_t kFriendlyName[] = L"AURORA AUDIO Professional Equalizer APO";

class AuroraApoFactory final : public IClassFactory {
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == __uuidof(IUnknown) || riid == __uuidof(IClassFactory)) {
            *ppv = static_cast<IClassFactory*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return static_cast<ULONG>(refCount_.fetch_add(1) + 1); }
    ULONG STDMETHODCALLTYPE Release() override {
        const ULONG count = static_cast<ULONG>(refCount_.fetch_sub(1) - 1);
        if (count == 0) delete this;
        return count;
    }
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        *ppv = nullptr;
        if (outer) return CLASS_E_NOAGGREGATION;
        aurora::g_apoObjectCount.fetch_add(1);
        auto* apo = new (std::nothrow) aurora::AuroraApo();
        if (!apo) {
            aurora::g_apoObjectCount.fetch_sub(1);
            return E_OUTOFMEMORY;
        }
        const HRESULT hr = apo->QueryInterface(riid, ppv);
        apo->Release();
        return hr;
    }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL lock) override {
        if (lock)
            g_lockCount.fetch_add(1);
        else
            g_lockCount.fetch_sub(1);
        return S_OK;
    }

private:
    std::atomic<ULONG> refCount_{1};
};

std::wstring ClsidString(REFCLSID clsid) {
    wchar_t buf[64]{};
    StringFromGUID2(clsid, buf, static_cast<int>(std::size(buf)));
    return buf;
}

} // namespace

extern "C" BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID /*reserved*/) {
    if (reason == DLL_PROCESS_ATTACH) {
        g_module = instance;
        DisableThreadLibraryCalls(instance);
    }
    return TRUE;
}

extern "C" HRESULT STDAPICALLTYPE DllGetClassObject(REFCLSID rclsid, REFIID riid, LPVOID* ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (!IsEqualCLSID(rclsid, CLSID_AuroraApo)) return CLASS_E_CLASSNOTAVAILABLE;
    auto* factory = new (std::nothrow) AuroraApoFactory();
    if (!factory) return E_OUTOFMEMORY;
    const HRESULT hr = factory->QueryInterface(riid, ppv);
    factory->Release();
    return hr;
}

extern "C" HRESULT STDAPICALLTYPE DllCanUnloadNow() {
    return (aurora::g_apoObjectCount.load() == 0 && g_lockCount.load() == 0) ? S_OK : S_FALSE;
}

extern "C" HRESULT STDAPICALLTYPE DllRegisterServer() {
    if (!g_module) return E_FAIL;
    wchar_t modulePath[MAX_PATH]{};
    const DWORD len = GetModuleFileNameW(g_module, modulePath, MAX_PATH);
    if (len == 0 || len >= MAX_PATH) return HRESULT_FROM_WIN32(GetLastError());

    const std::wstring clsid = ClsidString(CLSID_AuroraApo);
    const std::wstring base = L"SOFTWARE\\Classes\\CLSID\\" + clsid;
    HKEY clsidKey = nullptr;
    LONG rc = RegCreateKeyExW(HKEY_LOCAL_MACHINE, base.c_str(), 0, nullptr, 0, KEY_WRITE, nullptr, &clsidKey, nullptr);
    if (rc != ERROR_SUCCESS) return HRESULT_FROM_WIN32(rc);
    RegSetValueExW(clsidKey, nullptr, 0, REG_SZ, reinterpret_cast<const BYTE*>(kFriendlyName),
                   static_cast<DWORD>((wcslen(kFriendlyName) + 1) * sizeof(wchar_t)));

    HKEY inproc = nullptr;
    rc = RegCreateKeyExW(clsidKey, L"InprocServer32", 0, nullptr, 0, KEY_WRITE, nullptr, &inproc, nullptr);
    if (rc == ERROR_SUCCESS) {
        RegSetValueExW(inproc, nullptr, 0, REG_SZ, reinterpret_cast<const BYTE*>(modulePath),
                       static_cast<DWORD>((wcslen(modulePath) + 1) * sizeof(wchar_t)));
        const wchar_t threading[] = L"Both";
        RegSetValueExW(inproc, L"ThreadingModel", 0, REG_SZ, reinterpret_cast<const BYTE*>(threading),
                       static_cast<DWORD>(sizeof(threading)));
        RegCloseKey(inproc);
    }
    RegCloseKey(clsidKey);
    return rc == ERROR_SUCCESS ? S_OK : HRESULT_FROM_WIN32(rc);
}

extern "C" HRESULT STDAPICALLTYPE DllUnregisterServer() {
    const std::wstring clsid = ClsidString(CLSID_AuroraApo);
    const std::wstring base = L"SOFTWARE\\Classes\\CLSID\\" + clsid;
    const LONG rc = RegDeleteTreeW(HKEY_LOCAL_MACHINE, base.c_str());
    return (rc == ERROR_SUCCESS || rc == ERROR_FILE_NOT_FOUND) ? S_OK : HRESULT_FROM_WIN32(rc);
}
