// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <string>

static int Fail(const wchar_t* text) {
    MessageBoxW(nullptr, text, L"晴窗 Aozora", MB_OK | MB_ICONERROR);
    return 1;
}

static bool Inspect(const std::wstring& file, BY_HANDLE_FILE_INFORMATION& info) {
    HANDLE h = CreateFileW(file.c_str(), FILE_READ_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_DELETE,
        nullptr, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    BOOL ok = GetFileInformationByHandle(h, &info);
    CloseHandle(h);
    return ok && !(info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT);
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, LPWSTR arguments, int) {
    std::wstring path(32768, L'\0');
    DWORD length = GetModuleFileNameW(nullptr, path.data(), static_cast<DWORD>(path.size()));
    if (!length || length >= path.size()) return Fail(L"无法确定晴窗的安装目录。");
    path.resize(length);

    BY_HANDLE_FILE_INFORMATION outer{}, inner{};
    if (!Inspect(path, outer)) return Fail(L"无法读取晴窗启动器。");
    path.resize(path.find_last_of(L'\\') + 1);
    for (auto directory : {L"Resources\\", L"Runtime\\"}) {
        path += directory;
        DWORD attrs = GetFileAttributesW(path.c_str());
        if (attrs == INVALID_FILE_ATTRIBUTES || !(attrs & FILE_ATTRIBUTE_DIRECTORY) ||
            (attrs & FILE_ATTRIBUTE_REPARSE_POINT))
            return Fail(L"找不到运行目录。请将 Resources 文件夹与晴窗启动器放在一起。");
    }
    path += L"Aozora.exe";
    if (!Inspect(path, inner))
        return Fail(L"无法读取 Resources\\Runtime\\Aozora.exe。请重新解压完整的晴窗安装包。");
    if (outer.dwVolumeSerialNumber == inner.dwVolumeSerialNumber &&
        outer.nFileIndexHigh == inner.nFileIndexHigh && outer.nFileIndexLow == inner.nFileIndexLow)
        return Fail(L"运行程序指向了启动器。请重新解压完整的晴窗安装包。");

    std::wstring command = L"\"" + path + L"\"";
    if (*arguments) command.append(L" ").append(arguments);
    STARTUPINFOW start{};
    start.cb = sizeof(start);
    PROCESS_INFORMATION process{};
    if (!CreateProcessW(path.c_str(), command.data(), nullptr, nullptr, FALSE, 0,
            nullptr, nullptr, &start, &process)) {
        auto code = GetLastError();
        return Fail((L"无法启动晴窗。Windows 错误代码 " + std::to_wstring(code) + L"。").c_str());
    }
    CloseHandle(process.hThread);
    CloseHandle(process.hProcess);
    return 0;
}
