// XZipShellExt.cpp - File Explorer context menu integration for XZip.
//
// Implements cascading IExplorerCommand submenu with full localization (Russian / English).
// When right-clicking any file or folder in Windows Explorer:
// Shows a single "XZip >" root item with the XZip icon.
// On hover ("выдвижное меню"), slides out context-aware actions:
//  - For archives: Open in XZip, Extract Here, Extract to "<Folder>\", Add to Archive...
//  - For files / folders: Add to Archive..., Compress to "<Name>.zip", Compress to "<Name>.7z", Compress to "<Name>.rar"

#include <windows.h>
#include <objbase.h>
#include <shobjidl_core.h>
#include <shlwapi.h>
#include <wrl/client.h>
#include <wrl/implements.h>
#include <wrl/module.h>
#include <string>
#include <string_view>
#include <vector>
#include <algorithm>

#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "shell32.lib")

using namespace Microsoft::WRL;

#define RETURN_IF_FAILED(hr) do { HRESULT _hr = (hr); if (FAILED(_hr)) return _hr; } while(0)

// {3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C10} - XZip Root Cascading Command
class __declspec(uuid("3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C10"))
XZipRootCommand;

// {3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C12} - Extract Here
class __declspec(uuid("3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C12"))
ExtractHereCommand;

// {3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C13} - Extract To Folder
class __declspec(uuid("3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C13"))
ExtractToFolderCommand;

// {3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C14} - Add To Archive (Dialog)
class __declspec(uuid("3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C14"))
AddToArchiveCommand;

// {3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C15} - Open In XZip
class __declspec(uuid("3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C15"))
OpenInXZipCommand;

// {3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C16} - Compress to .zip
class __declspec(uuid("3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C16"))
CompressToZipCommand;

// {3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C17} - Compress to .7z
class __declspec(uuid("3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C17"))
CompressTo7zCommand;

// {3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C18} - Compress to .rar
class __declspec(uuid("3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C18"))
CompressToRarCommand;

namespace
{
    inline bool IsRussian()
    {
        LANGID lang = GetUserDefaultUILanguage();
        return PRIMARYLANGID(lang) == LANG_RUSSIAN;
    }

    std::wstring GetModuleDirectory()
    {
        wchar_t buf[MAX_PATH] = {};
        HMODULE hMod = nullptr;
        GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
                           GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                           reinterpret_cast<LPCWSTR>(&GetModuleDirectory), &hMod);
        if (hMod) GetModuleFileNameW(hMod, buf, MAX_PATH);
        std::wstring path = buf;
        auto pos = path.find_last_of(L"\\/");
        return pos == std::wstring::npos ? L"" : path.substr(0, pos);
    }

    std::wstring GetIconPath()
    {
        std::wstring icon = GetModuleDirectory() + L"\\XZip.ico";
        if (PathFileExistsW(icon.c_str())) return icon;
        return L"";
    }

    HRESULT LaunchHelper(const std::wstring& verb, const std::vector<std::wstring>& args)
    {
        std::wstring exe = GetModuleDirectory() + L"\\xzip-helper.exe";

        std::wstring cmd = L"\"" + exe + L"\" " + verb;
        for (const auto& a : args)
        {
            cmd += L" \"" + a + L"\"";
        }

        STARTUPINFOW si{ sizeof(si) };
        PROCESS_INFORMATION pi{};
        si.dwFlags = STARTF_USESHOWWINDOW;
        si.wShowWindow = SW_HIDE;

        std::vector<wchar_t> mutableCmd(cmd.begin(), cmd.end());
        mutableCmd.push_back(L'\0');

        if (!CreateProcessW(nullptr, mutableCmd.data(), nullptr, nullptr, FALSE,
                            CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi))
        {
            return HRESULT_FROM_WIN32(GetLastError());
        }
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return S_OK;
    }

    std::wstring UrlEncodeUtf8(const std::wstring& input)
    {
        if (input.empty()) return L"";
        int len = WideCharToMultiByte(CP_UTF8, 0, input.c_str(), static_cast<int>(input.size()), nullptr, 0, nullptr, nullptr);
        if (len <= 0) return input;
        std::string utf8(len, '\0');
        WideCharToMultiByte(CP_UTF8, 0, input.c_str(), static_cast<int>(input.size()), utf8.data(), len, nullptr, nullptr);

        static constexpr wchar_t hex[] = L"0123456789ABCDEF";
        std::wstring out;
        out.reserve(utf8.size() * 2);
        for (unsigned char c : utf8)
        {
            if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ||
                c == '-' || c == '_' || c == '.' || c == '~')
            {
                out.push_back(static_cast<wchar_t>(c));
            }
            else
            {
                out.push_back(L'%');
                out.push_back(hex[(c >> 4) & 0xF]);
                out.push_back(hex[c & 0xF]);
            }
        }
        return out;
    }

    HRESULT LaunchAppByProtocol(const std::wstring& action, const std::wstring& path)
    {
        std::wstring url = L"xzip://" + action + L"?path=" + UrlEncodeUtf8(path);
        SHELLEXECUTEINFOW info{};
        info.cbSize = sizeof(info);
        info.fMask = SEE_MASK_NOASYNC;
        info.lpVerb = L"open";
        info.lpFile = url.c_str();
        info.nShow = SW_SHOWNORMAL;
        return ShellExecuteExW(&info) ? S_OK : HRESULT_FROM_WIN32(GetLastError());
    }

    bool IsArchiveFile(const std::wstring& path)
    {
        const wchar_t* exts[] = { L".zip", L".7z", L".rar", L".tar", L".tgz", L".gz", L".bz2", L".tbz2", L".tbz" };
        for (auto* ext : exts)
        {
            if (PathMatchSpecW(path.c_str(), (std::wstring(L"*") + ext).c_str())) return true;
        }
        return path.size() > 7 &&
            (_wcsicmp(path.c_str() + path.size() - 7, L".tar.gz") == 0 ||
             (path.size() > 8 && _wcsicmp(path.c_str() + path.size() - 8, L".tar.bz2") == 0));
    }

    HRESULT CollectPaths(IShellItemArray* items, std::vector<std::wstring>& out)
    {
        if (!items) return E_INVALIDARG;
        DWORD count = 0;
        RETURN_IF_FAILED(items->GetCount(&count));
        for (DWORD i = 0; i < count; ++i)
        {
            ComPtr<IShellItem> item;
            if (FAILED(items->GetItemAt(i, &item))) continue;
            wchar_t* path = nullptr;
            if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path)
            {
                out.emplace_back(path);
                CoTaskMemFree(path);
            }
        }
        return S_OK;
    }

    std::wstring GetBaseName(const std::wstring& path)
    {
        auto pos = path.find_last_of(L"\\/");
        std::wstring filename = (pos == std::wstring::npos) ? path : path.substr(pos + 1);

        if (filename.size() > 7 && _wcsicmp(filename.c_str() + filename.size() - 7, L".tar.gz") == 0)
            return filename.substr(0, filename.size() - 7);
        if (filename.size() > 8 && _wcsicmp(filename.c_str() + filename.size() - 8, L".tar.bz2") == 0)
            return filename.substr(0, filename.size() - 8);

        auto dotPos = filename.find_last_of(L'.');
        if (dotPos != std::wstring::npos && dotPos > 0)
        {
            return filename.substr(0, dotPos);
        }
        return filename;
    }

    std::wstring GetDirectoryPath(const std::wstring& path)
    {
        auto pos = path.find_last_of(L"\\/");
        return (pos == std::wstring::npos) ? L"" : path.substr(0, pos);
    }
}

// Enumerator for cascading subcommands
class EnumExplorerCommands
    : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IEnumExplorerCommand>
{
public:
    EnumExplorerCommands(std::vector<ComPtr<IExplorerCommand>> commands)
        : _commands(std::move(commands)), _index(0) {}

    IFACEMETHODIMP Next(ULONG celt, IExplorerCommand** pUICommand, ULONG* pceltFetched) override
    {
        if (pceltFetched) *pceltFetched = 0;
        if (!pUICommand) return E_POINTER;
        if (celt == 0) return S_OK;

        ULONG count = 0;
        while (_index < _commands.size() && count < celt)
        {
            pUICommand[count] = _commands[_index].Get();
            pUICommand[count]->AddRef();
            ++count;
            ++_index;
        }

        if (pceltFetched) *pceltFetched = count;
        return (count == celt) ? S_OK : S_FALSE;
    }

    IFACEMETHODIMP Skip(ULONG celt) override
    {
        _index += celt;
        if (_index > _commands.size())
        {
            _index = static_cast<ULONG>(_commands.size());
            return S_FALSE;
        }
        return S_OK;
    }

    IFACEMETHODIMP Reset() override
    {
        _index = 0;
        return S_OK;
    }

    IFACEMETHODIMP Clone(IEnumExplorerCommand** ppenum) override
    {
        if (!ppenum) return E_POINTER;
        auto clone = Make<EnumExplorerCommands>(_commands);
        clone->_index = _index;
        return clone.CopyTo(ppenum);
    }

private:
    std::vector<ComPtr<IExplorerCommand>> _commands;
    ULONG _index = 0;
};

// Base implementation reused by every command type.
template <typename TDerived>
class CommandBase
    : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IExplorerCommand, IObjectWithSite>
{
public:
    CommandBase() = default;
    explicit CommandBase(std::vector<std::wstring> paths) : _paths(std::move(paths)) {}

    // IExplorerCommand
    IFACEMETHODIMP GetTitle(IShellItemArray* items, LPWSTR* title) override
    {
        EnsurePaths(items);
        return SHStrDupW(static_cast<TDerived*>(this)->GetTitleString(_paths).c_str(), title);
    }

    IFACEMETHODIMP GetIcon(IShellItemArray*, LPWSTR* icon) override
    {
        std::wstring iconPath = GetIconPath();
        if (!iconPath.empty())
        {
            return SHStrDupW(iconPath.c_str(), icon);
        }
        *icon = nullptr;
        return E_NOTIMPL;
    }

    IFACEMETHODIMP GetToolTip(IShellItemArray*, LPWSTR* tooltip) override
    {
        *tooltip = nullptr;
        return E_NOTIMPL;
    }

    IFACEMETHODIMP GetCanonicalName(GUID* guid) override
    {
        *guid = static_cast<TDerived*>(this)->CanonicalGuid();
        return S_OK;
    }

    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
    {
        EnsurePaths(items);
        *state = static_cast<TDerived*>(this)->ShouldShow(_paths)
            ? ECS_ENABLED : ECS_HIDDEN;
        return S_OK;
    }

    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        EnsurePaths(items);
        return static_cast<TDerived*>(this)->Run(_paths);
    }

    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
    {
        *flags = ECF_DEFAULT;
        return S_OK;
    }

    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** ppEnum) override
    {
        *ppEnum = nullptr;
        return E_NOTIMPL;
    }

    // IObjectWithSite (no-op; we don't host inside an explorer site)
    IFACEMETHODIMP SetSite(IUnknown*) override { return S_OK; }
    IFACEMETHODIMP GetSite(REFIID, void** ppv) override { *ppv = nullptr; return E_NOINTERFACE; }

protected:
    void EnsurePaths(IShellItemArray* items)
    {
        if (items && _paths.empty())
        {
            CollectPaths(items, _paths);
        }
    }

    std::vector<std::wstring> _paths;
};

// ===== Concrete commands =====

class ExtractHereCommand : public CommandBase<ExtractHereCommand>
{
public:
    using CommandBase::CommandBase;

    std::wstring GetTitleString(const std::vector<std::wstring>&) const
    {
        return IsRussian() ? L"Распаковать здесь" : L"Extract Here";
    }

    GUID CanonicalGuid() const { return __uuidof(ExtractHereCommand); }

    bool ShouldShow(const std::vector<std::wstring>& paths) const
    {
        return paths.size() == 1 && IsArchiveFile(paths[0]);
    }

    HRESULT Run(const std::vector<std::wstring>& paths) const
    {
        if (paths.empty()) return E_INVALIDARG;
        return LaunchAppByProtocol(L"extract-here", paths[0]);
    }
};

class ExtractToFolderCommand : public CommandBase<ExtractToFolderCommand>
{
public:
    using CommandBase::CommandBase;

    std::wstring GetTitleString(const std::vector<std::wstring>& paths) const
    {
        std::wstring folder = paths.empty() ? L"" : GetBaseName(paths[0]);
        if (IsRussian())
        {
            return folder.empty() ? L"Распаковать в папку" : (L"Распаковать в \"" + folder + L"\\\"");
        }
        return folder.empty() ? L"Extract to folder" : (L"Extract to \"" + folder + L"\\\"");
    }

    GUID CanonicalGuid() const { return __uuidof(ExtractToFolderCommand); }

    bool ShouldShow(const std::vector<std::wstring>& paths) const
    {
        return paths.size() == 1 && IsArchiveFile(paths[0]);
    }

    HRESULT Run(const std::vector<std::wstring>& paths) const
    {
        if (paths.empty()) return E_INVALIDARG;
        return LaunchAppByProtocol(L"extract-to", paths[0]);
    }
};

class OpenInXZipCommand : public CommandBase<OpenInXZipCommand>
{
public:
    using CommandBase::CommandBase;

    std::wstring GetTitleString(const std::vector<std::wstring>&) const
    {
        return IsRussian() ? L"Открыть в XZip" : L"Open in XZip";
    }

    GUID CanonicalGuid() const { return __uuidof(OpenInXZipCommand); }

    bool ShouldShow(const std::vector<std::wstring>& paths) const
    {
        return paths.size() == 1 && IsArchiveFile(paths[0]);
    }

    HRESULT Run(const std::vector<std::wstring>& paths) const
    {
        if (paths.empty()) return E_INVALIDARG;
        return LaunchAppByProtocol(L"open", paths[0]);
    }
};

class AddToArchiveCommand : public CommandBase<AddToArchiveCommand>
{
public:
    using CommandBase::CommandBase;

    std::wstring GetTitleString(const std::vector<std::wstring>&) const
    {
        return IsRussian() ? L"Добавить в архив XZip..." : L"Add to XZip Archive...";
    }

    GUID CanonicalGuid() const { return __uuidof(AddToArchiveCommand); }

    bool ShouldShow(const std::vector<std::wstring>&) const { return true; }

    HRESULT Run(const std::vector<std::wstring>& paths) const
    {
        if (paths.empty()) return E_INVALIDARG;
        return LaunchAppByProtocol(L"create", paths[0]);
    }
};

class CompressToZipCommand : public CommandBase<CompressToZipCommand>
{
public:
    using CommandBase::CommandBase;

    std::wstring GetTitleString(const std::vector<std::wstring>& paths) const
    {
        std::wstring name = paths.empty() ? L"Archive" : GetBaseName(paths[0]);
        return IsRussian() ? (L"Сжать в \"" + name + L".zip\"") : (L"Compress to \"" + name + L".zip\"");
    }

    GUID CanonicalGuid() const { return __uuidof(CompressToZipCommand); }

    bool ShouldShow(const std::vector<std::wstring>& paths) const { return !paths.empty(); }

    HRESULT Run(const std::vector<std::wstring>& paths) const
    {
        if (paths.empty()) return E_INVALIDARG;
        std::wstring dir = GetDirectoryPath(paths[0]);
        std::wstring base = GetBaseName(paths[0]);
        std::wstring zip = (dir.empty() ? L"" : dir + L"\\") + base + L".zip";

        std::vector<std::wstring> args;
        args.push_back(zip);
        for (const auto& p : paths) args.push_back(p);
        return LaunchHelper(L"add", args);
    }
};

class CompressTo7zCommand : public CommandBase<CompressTo7zCommand>
{
public:
    using CommandBase::CommandBase;

    std::wstring GetTitleString(const std::vector<std::wstring>& paths) const
    {
        std::wstring name = paths.empty() ? L"Archive" : GetBaseName(paths[0]);
        return IsRussian() ? (L"Сжать в \"" + name + L".7z\"") : (L"Compress to \"" + name + L".7z\"");
    }

    GUID CanonicalGuid() const { return __uuidof(CompressTo7zCommand); }

    bool ShouldShow(const std::vector<std::wstring>& paths) const { return !paths.empty(); }

    HRESULT Run(const std::vector<std::wstring>& paths) const
    {
        if (paths.empty()) return E_INVALIDARG;
        std::wstring dir = GetDirectoryPath(paths[0]);
        std::wstring base = GetBaseName(paths[0]);
        std::wstring sevenZip = (dir.empty() ? L"" : dir + L"\\") + base + L".7z";

        std::vector<std::wstring> args;
        args.push_back(sevenZip);
        for (const auto& p : paths) args.push_back(p);
        return LaunchHelper(L"add", args);
    }
};

class CompressToRarCommand : public CommandBase<CompressToRarCommand>
{
public:
    using CommandBase::CommandBase;

    std::wstring GetTitleString(const std::vector<std::wstring>& paths) const
    {
        std::wstring name = paths.empty() ? L"Archive" : GetBaseName(paths[0]);
        return IsRussian() ? (L"Сжать в \"" + name + L".rar\"") : (L"Compress to \"" + name + L".rar\"");
    }

    GUID CanonicalGuid() const { return __uuidof(CompressToRarCommand); }

    bool ShouldShow(const std::vector<std::wstring>& paths) const { return !paths.empty(); }

    HRESULT Run(const std::vector<std::wstring>& paths) const
    {
        if (paths.empty()) return E_INVALIDARG;
        std::wstring dir = GetDirectoryPath(paths[0]);
        std::wstring base = GetBaseName(paths[0]);
        std::wstring rar = (dir.empty() ? L"" : dir + L"\\") + base + L".rar";

        std::vector<std::wstring> args;
        args.push_back(rar);
        for (const auto& p : paths) args.push_back(p);
        return LaunchHelper(L"add", args);
    }
};

// Root cascading menu command: displays "XZip >" and expands into subcommands
class XZipRootCommand : public CommandBase<XZipRootCommand>
{
public:
    using CommandBase::CommandBase;

    std::wstring GetTitleString(const std::vector<std::wstring>&) const
    {
        return L"XZip";
    }

    GUID CanonicalGuid() const { return __uuidof(XZipRootCommand); }

    bool ShouldShow(const std::vector<std::wstring>&) const { return true; }

    HRESULT Run(const std::vector<std::wstring>&) const { return S_OK; }

    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
    {
        *flags = ECF_HASSUBCOMMANDS;
        return S_OK;
    }

    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** ppEnum) override
    {
        if (!ppEnum) return E_POINTER;
        *ppEnum = nullptr;

        std::vector<ComPtr<IExplorerCommand>> list;

        bool isSingleArchive = (_paths.size() == 1 && IsArchiveFile(_paths[0]));

        if (isSingleArchive)
        {
            list.push_back(Make<OpenInXZipCommand>(_paths));
            list.push_back(Make<ExtractHereCommand>(_paths));
            list.push_back(Make<ExtractToFolderCommand>(_paths));
            list.push_back(Make<AddToArchiveCommand>(_paths));
        }
        else
        {
            list.push_back(Make<AddToArchiveCommand>(_paths));
            list.push_back(Make<CompressToZipCommand>(_paths));
            list.push_back(Make<CompressTo7zCommand>(_paths));
            list.push_back(Make<CompressToRarCommand>(_paths));
        }

        auto enumerator = Make<EnumExplorerCommands>(std::move(list));
        return enumerator.CopyTo(ppEnum);
    }
};

CoCreatableClass(XZipRootCommand);
CoCreatableClass(ExtractHereCommand);
CoCreatableClass(ExtractToFolderCommand);
CoCreatableClass(AddToArchiveCommand);
CoCreatableClass(OpenInXZipCommand);
CoCreatableClass(CompressToZipCommand);
CoCreatableClass(CompressTo7zCommand);
CoCreatableClass(CompressToRarCommand);

// === DLL plumbing ===

STDAPI DllGetActivationFactory(_In_ HSTRING activatableClassId, _COM_Outptr_ IActivationFactory** factory)
{
    return Module<InProc>::GetModule().GetActivationFactory(activatableClassId, factory);
}

STDAPI DllCanUnloadNow()
{
    return Module<InProc>::GetModule().GetObjectCount() == 0 ? S_OK : S_FALSE;
}

STDAPI DllGetClassObject(REFCLSID rclsid, REFIID riid, _COM_Outptr_ LPVOID FAR* ppv)
{
    return Module<InProc>::GetModule().GetClassObject(rclsid, riid, ppv);
}
