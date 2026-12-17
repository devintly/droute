#include "pch.h"
#include "src/core/config.hpp"

#include <cstdlib>

namespace droute {

    Config g_cfg;

    static constexpr wchar_t kIniSection[] = L"droute";
    static constexpr wchar_t kIniFileName[] = L"droute.ini";

    static std::string WideToAnsi(const wchar_t* s) {
        if (!s || !*s)
            return {};

        int len = WideCharToMultiByte(CP_ACP, 0, s, -1, nullptr, 0, nullptr, nullptr);
        if (len <= 1)
            return {};

        std::string out(static_cast<size_t>(len - 1), '\0');
        WideCharToMultiByte(CP_ACP, 0, s, -1, &out[0], len, nullptr, nullptr);
        return out;
    }

    static bool TryGetIniPath(wchar_t* out, DWORD size) {
        if (!out || size == 0)
            return false;

        HMODULE module = nullptr;
        if (!GetModuleHandleExW(
                GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                reinterpret_cast<LPCWSTR>(&TryGetIniPath),
                &module) || !module) {
            return false;
        }

        DWORD len = GetModuleFileNameW(module, out, size);
        if (len == 0 || len >= size)
            return false;

        wchar_t* slash = wcsrchr(out, L'\\');
        if (!slash)
            slash = wcsrchr(out, L'/');
        if (!slash)
            return false;

        const size_t destChars = static_cast<size_t>(size - (slash + 1 - out));
        return wcscpy_s(slash + 1, destChars, kIniFileName) == 0;
    }

    static bool FileExistsW(const wchar_t* path) {
        DWORD attrs = GetFileAttributesW(path);
        return attrs != INVALID_FILE_ATTRIBUTES && !(attrs & FILE_ATTRIBUTE_DIRECTORY);
    }

    bool Config::Load() {
        wchar_t iniPath[MAX_PATH] = {};
        const bool hasIni = TryGetIniPath(iniPath, MAX_PATH) && FileExistsW(iniPath);

        HKEY hKey = nullptr;
        LONG res = ERROR_FILE_NOT_FOUND;
        bool hasRegistryConfig = false;
        HKEY proxy = nullptr;
        if (!hasIni) {
            res = RegOpenKeyExA(HKEY_CURRENT_USER, "Software\\droute", 0, KEY_READ, &hKey);
            hasRegistryConfig = res == ERROR_SUCCESS;
            if (hasRegistryConfig)
                RegOpenKeyExA(hKey, "proxy", 0, KEY_QUERY_VALUE, &proxy);
        }

        const char* sourceName = hasIni ? "ini" : (hasRegistryConfig ? "registry" : "defaults");

        auto ReadString = [&](const char* name, std::string& out) {
            if (hasIni) {
                int wlen = MultiByteToWideChar(CP_UTF8, 0, name, -1, nullptr, 0);
                if (wlen <= 1)
                    return;
                std::wstring wname(static_cast<size_t>(wlen), L'\0');
                MultiByteToWideChar(CP_UTF8, 0, name, -1, &wname[0], wlen);
                wchar_t buf[512] = {};
                DWORD n = GetPrivateProfileStringW(kIniSection, wname.c_str(), L"", buf, 512, iniPath);
                if (n > 0)
                    out = WideToAnsi(buf);
                return;
            }
            DWORD size = 0;
            if (!proxy || RegGetValueA(proxy, nullptr, name, RRF_RT_REG_SZ, nullptr, nullptr, &size) != ERROR_SUCCESS)
                return;

            std::vector<char> buf(size + 1, '\0');
            if (RegGetValueA(proxy, nullptr, name, RRF_RT_REG_SZ, nullptr, buf.data(), &size) == ERROR_SUCCESS)
                out.assign(buf.data());
        };

        auto ReadDword = [&](HKEY key, const char* name, uint32_t& out) {
            if (hasIni) {
                int wlen = MultiByteToWideChar(CP_UTF8, 0, name, -1, nullptr, 0);
                if (wlen <= 1)
                    return false;
                std::wstring wname(static_cast<size_t>(wlen), L'\0');
                MultiByteToWideChar(CP_UTF8, 0, name, -1, &wname[0], wlen);
                wchar_t buf[64] = {};
                DWORD n = GetPrivateProfileStringW(kIniSection, wname.c_str(), L"", buf, 64, iniPath);
                if (n == 0)
                    return false;
                wchar_t* end = nullptr;
                unsigned long val = wcstoul(buf, &end, 10);
                if (end == buf || *end != L'\0')
                    return false;
                out = static_cast<uint32_t>(val);
                return true;
            }
            DWORD size = sizeof(out);
            return key && RegGetValueA(key, nullptr, name, RRF_RT_REG_DWORD, nullptr, &out, &size) == ERROR_SUCCESS;
        };

        uint32_t tmp = 0;
        uint32_t invalidLogLevelValue = 0;
        bool invalidLogLevel = false;
        if (ReadDword(hKey, "LogLevel", tmp)) {
            if (tmp <= static_cast<uint32_t>(LogLevel::Off)) {
                logLevel = static_cast<LogLevel>(tmp);
            } else {
                invalidLogLevel = true;
                invalidLogLevelValue = tmp;
            }
        }
        Logger::SetLevel(logLevel);

        if (invalidLogLevel)
            LOG_WARN("invalid LogLevel=%u, using default %s", invalidLogLevelValue, LevelToString(logLevel));

        if (!hasIni && !hasRegistryConfig)
            LOG_WARN("registry key not found (error=%ld), using defaults", res);

        ReadString("Host", host);
        if (host.empty()) {
            host = "127.0.0.1";
            LOG_WARN("proxy host is empty, using default %s", host.c_str());
        }

        uint32_t portTmp = port;
        if (ReadDword(proxy, "Port", portTmp)) {
            if (portTmp > 0 && portTmp <= UINT16_MAX) {
                port = static_cast<uint16_t>(portTmp);
            } else {
                LOG_WARN("invalid proxy port %u, using default %u", portTmp, port);
            }
        }

        ReadString("User", user);
        ReadString("Password", password);

        if (ReadDword(proxy, "ConnectTimeout", tmp)) {
            if (tmp >= 100 && tmp <= INT_MAX)
                connectTimeout = tmp;
            else
                LOG_WARN("invalid ConnectTimeout=%u, using default %u", tmp, connectTimeout);
        }
        if (ReadDword(proxy, "ReconnectInterval", tmp)) {
            if (tmp >= 100 && tmp <= INT_MAX)
                reconnectInterval = tmp;
            else
                LOG_WARN("invalid ReconnectInterval=%u, using default %u", tmp, reconnectInterval);
        }

        if (proxy)
            RegCloseKey(proxy);
        if (hKey)
            RegCloseKey(hKey);

        const char* authState = "set";
        if (user.empty() && password.empty()) {
            authState = "none";
        } else if (user.empty() || password.empty()) {
            authState = "incomplete";
            LOG_WARN("proxy credentials are incomplete; authentication is disabled");
            user.clear();
            password.clear();
        }

        LOG_INFO("event=config.loaded source=%s proxy=%s:%u auth=%s connect_timeout_ms=%u reconnect_interval_ms=%u log_level=%s",
                 sourceName, host.c_str(), port, authState, connectTimeout,
                 reconnectInterval, LevelToString(logLevel));

        return hasIni || hasRegistryConfig;
    }

}
