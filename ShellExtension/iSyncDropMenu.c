#define COBJMACROS
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <objbase.h>
#include <stdlib.h>
#include <string.h>

// {8B4F2C1A-7E31-4A9D-9F62-3D1A5C8E4B20}
static const GUID CLSID_ISyncDropMenu = {
    0x8b4f2c1a, 0x7e31, 0x4a9d, { 0x9f, 0x62, 0x3d, 0x1a, 0x5c, 0x8e, 0x4b, 0x20 }
};

static HINSTANCE g_hInst = NULL;
static LONG g_cRefModule = 0;

typedef struct {
    char *data;
    size_t len;
    size_t cap;
} StrBuf;

static int sb_reserve(StrBuf *b, size_t extra) {
    if (b->len + extra + 1 <= b->cap) return 1;
    size_t next = b->cap ? b->cap * 2 : 1024;
    while (next < b->len + extra + 1) next *= 2;
    char *p = (char *)realloc(b->data, next);
    if (!p) return 0;
    b->data = p;
    b->cap = next;
    return 1;
}

static int sb_append_n(StrBuf *b, const char *s, size_t n) {
    if (!sb_reserve(b, n)) return 0;
    memcpy(b->data + b->len, s, n);
    b->len += n;
    b->data[b->len] = '\0';
    return 1;
}

static int sb_append_json_wide(StrBuf *b, const wchar_t *ws) {
    int utf8Len = WideCharToMultiByte(CP_UTF8, 0, ws, -1, NULL, 0, NULL, NULL);
    if (utf8Len <= 0) return 0;
    char *u8 = (char *)malloc((size_t)utf8Len);
    if (!u8) return 0;
    WideCharToMultiByte(CP_UTF8, 0, ws, -1, u8, utf8Len, NULL, NULL);
    int ok = sb_append_n(b, "\"", 1);
    for (int i = 0; ok && u8[i]; i++) {
        unsigned char c = (unsigned char)u8[i];
        if (c == '\\') ok = sb_append_n(b, "\\\\", 2);
        else if (c == '"') ok = sb_append_n(b, "\\\"", 2);
        else if (c == '\n') ok = sb_append_n(b, "\\n", 2);
        else if (c == '\r') ok = sb_append_n(b, "\\r", 2);
        else if (c == '\t') ok = sb_append_n(b, "\\t", 2);
        else if (c >= 0x20) ok = sb_append_n(b, (const char *)&c, 1);
    }
    if (ok) ok = sb_append_n(b, "\"", 1);
    free(u8);
    return ok;
}

typedef struct {
    wchar_t *data;
    size_t len;
    size_t cap;
} WBuf;

static int wb_append(WBuf *b, const wchar_t *s) {
    size_t n = wcslen(s);
    if (b->len + n + 1 > b->cap) {
        size_t next = b->cap ? b->cap * 2 : 1024;
        while (next < b->len + n + 1) next *= 2;
        wchar_t *p = (wchar_t *)realloc(b->data, next * sizeof(wchar_t));
        if (!p) return 0;
        b->data = p;
        b->cap = next;
    }
    memcpy(b->data + b->len, s, n * sizeof(wchar_t));
    b->len += n;
    b->data[b->len] = L'\0';
    return 1;
}

static int get_exe_path(wchar_t *out, DWORD cap) {
    DWORD n = GetModuleFileNameW(g_hInst, out, cap);
    if (n == 0 || n >= cap) return 0;
    wchar_t *slash = wcsrchr(out, L'\\');
    if (!slash) return 0;
    wcscpy(slash + 1, L"iSyncDrop.exe");
    return 1;
}

static int try_send_pipe(const char *json, size_t len) {
    const wchar_t *pipeName = L"\\\\.\\pipe\\iSyncDrop_SendTo_IPC";
    HANDLE h = CreateFileW(pipeName, GENERIC_WRITE, 0, NULL, OPEN_EXISTING, 0, NULL);
    if (h == INVALID_HANDLE_VALUE && GetLastError() == ERROR_PIPE_BUSY) {
        if (WaitNamedPipeW(pipeName, 500))
            h = CreateFileW(pipeName, GENERIC_WRITE, 0, NULL, OPEN_EXISTING, 0, NULL);
    }
    if (h == INVALID_HANDLE_VALUE) return 0;
    DWORD written = 0;
    BOOL ok = WriteFile(h, json, (DWORD)len, &written, NULL);
    FlushFileBuffers(h);
    CloseHandle(h);
    return ok && written == (DWORD)len;
}

/* ---------- IExplorerCommand implementation ---------- */
typedef struct {
    IExplorerCommand iface;
    LONG ref;
} SyncDropCommand;

static HRESULT STDMETHODCALLTYPE Cmd_QueryInterface(IExplorerCommand *This, REFIID riid, void **ppv) {
    if (!ppv) return E_POINTER;
    if (IsEqualIID(riid, &IID_IUnknown) || IsEqualIID(riid, &IID_IExplorerCommand)) {
        *ppv = This;
        IExplorerCommand_AddRef(This);
        return S_OK;
    }
    *ppv = NULL;
    return E_NOINTERFACE;
}

static ULONG STDMETHODCALLTYPE Cmd_AddRef(IExplorerCommand *This) {
    SyncDropCommand *self = (SyncDropCommand *)This;
    return (ULONG)InterlockedIncrement(&self->ref);
}

static ULONG STDMETHODCALLTYPE Cmd_Release(IExplorerCommand *This) {
    SyncDropCommand *self = (SyncDropCommand *)This;
    ULONG r = (ULONG)InterlockedDecrement(&self->ref);
    if (r == 0) {
        free(self);
        InterlockedDecrement(&g_cRefModule);
    }
    return r;
}

static HRESULT STDMETHODCALLTYPE Cmd_GetTitle(IExplorerCommand *This, IShellItemArray *psiItemArray, LPWSTR *ppszName) {
    (void)This; (void)psiItemArray;
    return SHStrDupW(L"G\x1EED" L"i qua iSyncDrop", ppszName);
}

static HRESULT STDMETHODCALLTYPE Cmd_GetIcon(IExplorerCommand *This, IShellItemArray *psiItemArray, LPWSTR *ppszIcon) {
    (void)This; (void)psiItemArray;
    wchar_t exe[MAX_PATH + 32];
    if (!get_exe_path(exe, MAX_PATH)) return E_FAIL;
    wcscat(exe, L",0");
    return SHStrDupW(exe, ppszIcon);
}

static HRESULT STDMETHODCALLTYPE Cmd_GetToolTip(IExplorerCommand *This, IShellItemArray *psiItemArray, LPWSTR *ppszInfotip) {
    (void)This; (void)psiItemArray;
    return SHStrDupW(L"G\x1EED" L"i t\x1EC7p qua iSyncDrop", ppszInfotip);
}

static HRESULT STDMETHODCALLTYPE Cmd_GetCanonicalName(IExplorerCommand *This, GUID *pguidCommandName) {
    (void)This;
    if (!pguidCommandName) return E_POINTER;
    *pguidCommandName = CLSID_ISyncDropMenu;
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE Cmd_GetState(IExplorerCommand *This, IShellItemArray *psiItemArray, BOOL fOkToBeSlow, EXPCMDSTATE *pCmdState) {
    (void)This; (void)psiItemArray; (void)fOkToBeSlow;
    if (!pCmdState) return E_POINTER;
    *pCmdState = ECS_ENABLED;
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE Cmd_Invoke(IExplorerCommand *This, IShellItemArray *psiItemArray, IBindCtx *pbc) {
    (void)This; (void)pbc;
    if (!psiItemArray) return E_INVALIDARG;
    DWORD count = 0;
    if (FAILED(IShellItemArray_GetCount(psiItemArray, &count)) || count == 0)
        return S_OK;

    StrBuf json = {0};
    WBuf cmdline = {0};
    wchar_t exe[MAX_PATH + 32];
    int hasExe = get_exe_path(exe, MAX_PATH);

    sb_append_n(&json, "[", 1);
    if (hasExe) {
        wb_append(&cmdline, L"\"");
        wb_append(&cmdline, exe);
        wb_append(&cmdline, L"\"");
    }

    DWORD added = 0;
    for (DWORD i = 0; i < count && added < 200; i++) {
        IShellItem *item = NULL;
        if (SUCCEEDED(IShellItemArray_GetItemAt(psiItemArray, i, &item)) && item) {
            LPWSTR path = NULL;
            if (SUCCEEDED(IShellItem_GetDisplayName(item, SIGDN_FILESYSPATH, &path)) && path) {
                if (added > 0) sb_append_n(&json, ",", 1);
                sb_append_json_wide(&json, path);
                if (hasExe && cmdline.len < 30000) {
                    wb_append(&cmdline, L" \"");
                    wb_append(&cmdline, path);
                    wb_append(&cmdline, L"\"");
                }
                CoTaskMemFree(path);
                added++;
            }
            IShellItem_Release(item);
        }
    }
    sb_append_n(&json, "]", 1);

    if (added > 0) {
        if (!try_send_pipe(json.data, json.len) && hasExe && cmdline.data) {
            STARTUPINFOW si;
            PROCESS_INFORMATION pi;
            ZeroMemory(&si, sizeof(si));
            ZeroMemory(&pi, sizeof(pi));
            si.cb = sizeof(si);
            if (CreateProcessW(exe, cmdline.data, NULL, NULL, FALSE, 0, NULL, NULL, &si, &pi)) {
                CloseHandle(pi.hProcess);
                CloseHandle(pi.hThread);
            }
        }
    }

    free(json.data);
    free(cmdline.data);
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE Cmd_GetFlags(IExplorerCommand *This, EXPCMDFLAGS *pFlags) {
    (void)This;
    if (!pFlags) return E_POINTER;
    *pFlags = ECF_DEFAULT;
    return S_OK;
}

static HRESULT STDMETHODCALLTYPE Cmd_EnumSubCommands(IExplorerCommand *This, IEnumExplorerCommand **ppEnum) {
    (void)This;
    if (ppEnum) *ppEnum = NULL;
    return E_NOTIMPL;
}

static IExplorerCommandVtbl g_cmdVtbl = {
    Cmd_QueryInterface,
    Cmd_AddRef,
    Cmd_Release,
    Cmd_GetTitle,
    Cmd_GetIcon,
    Cmd_GetToolTip,
    Cmd_GetCanonicalName,
    Cmd_GetState,
    Cmd_Invoke,
    Cmd_GetFlags,
    Cmd_EnumSubCommands
};

/* ---------- IClassFactory implementation ---------- */
typedef struct {
    IClassFactory iface;
    LONG ref;
} SyncDropFactory;

static HRESULT STDMETHODCALLTYPE Fac_QueryInterface(IClassFactory *This, REFIID riid, void **ppv) {
    if (!ppv) return E_POINTER;
    if (IsEqualIID(riid, &IID_IUnknown) || IsEqualIID(riid, &IID_IClassFactory)) {
        *ppv = This;
        IClassFactory_AddRef(This);
        return S_OK;
    }
    *ppv = NULL;
    return E_NOINTERFACE;
}

static ULONG STDMETHODCALLTYPE Fac_AddRef(IClassFactory *This) {
    SyncDropFactory *self = (SyncDropFactory *)This;
    return (ULONG)InterlockedIncrement(&self->ref);
}

static ULONG STDMETHODCALLTYPE Fac_Release(IClassFactory *This) {
    SyncDropFactory *self = (SyncDropFactory *)This;
    ULONG r = (ULONG)InterlockedDecrement(&self->ref);
    if (r == 0) {
        free(self);
        InterlockedDecrement(&g_cRefModule);
    }
    return r;
}

static HRESULT STDMETHODCALLTYPE Fac_CreateInstance(IClassFactory *This, IUnknown *pUnkOuter, REFIID riid, void **ppv) {
    (void)This;
    if (!ppv) return E_POINTER;
    *ppv = NULL;
    if (pUnkOuter) return CLASS_E_NOAGGREGATION;
    SyncDropCommand *cmd = (SyncDropCommand *)calloc(1, sizeof(SyncDropCommand));
    if (!cmd) return E_OUTOFMEMORY;
    cmd->iface.lpVtbl = &g_cmdVtbl;
    cmd->ref = 1;
    InterlockedIncrement(&g_cRefModule);
    HRESULT hr = IExplorerCommand_QueryInterface(&cmd->iface, riid, ppv);
    IExplorerCommand_Release(&cmd->iface);
    return hr;
}

static HRESULT STDMETHODCALLTYPE Fac_LockServer(IClassFactory *This, BOOL fLock) {
    (void)This;
    if (fLock) InterlockedIncrement(&g_cRefModule);
    else InterlockedDecrement(&g_cRefModule);
    return S_OK;
}

static IClassFactoryVtbl g_facVtbl = {
    Fac_QueryInterface,
    Fac_AddRef,
    Fac_Release,
    Fac_CreateInstance,
    Fac_LockServer
};

BOOL WINAPI DllMain(HINSTANCE hinst, DWORD reason, LPVOID reserved) {
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        g_hInst = hinst;
        DisableThreadLibraryCalls(hinst);
    }
    return TRUE;
}

HRESULT STDAPICALLTYPE DllCanUnloadNow(void) {
    return g_cRefModule == 0 ? S_OK : S_FALSE;
}

HRESULT STDAPICALLTYPE DllGetClassObject(REFCLSID rclsid, REFIID riid, LPVOID *ppv) {
    if (!ppv) return E_POINTER;
    *ppv = NULL;
    if (!IsEqualCLSID(rclsid, &CLSID_ISyncDropMenu))
        return CLASS_E_CLASSNOTAVAILABLE;
    SyncDropFactory *fac = (SyncDropFactory *)calloc(1, sizeof(SyncDropFactory));
    if (!fac) return E_OUTOFMEMORY;
    fac->iface.lpVtbl = &g_facVtbl;
    fac->ref = 1;
    InterlockedIncrement(&g_cRefModule);
    HRESULT hr = IClassFactory_QueryInterface(&fac->iface, riid, ppv);
    IClassFactory_Release(&fac->iface);
    return hr;
}
