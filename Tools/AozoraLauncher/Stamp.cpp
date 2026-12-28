// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <algorithm>
#include <vector>

struct Part {
    LPCWSTR type, name;
    WORD language;
    bool operator==(const Part&) const = default;
};

static BOOL CALLBACK AddLanguage(HMODULE, LPCWSTR type, LPCWSTR name, WORD lang, LONG_PTR list) {
    reinterpret_cast<std::vector<Part>*>(list)->push_back({type, name, lang});
    return TRUE;
}

static BOOL CALLBACK AddName(HMODULE module, LPCWSTR type, LPWSTR name, LONG_PTR list) {
    // Only accept the standalone player's known icon group and version record.
    if (!IS_INTRESOURCE(name) || (type == RT_GROUP_ICON && name != MAKEINTRESOURCE(103)) ||
        (type == RT_VERSION && name != MAKEINTRESOURCE(1))) return FALSE;
    return EnumResourceLanguagesW(module, type, name, AddLanguage, list);
}

static bool Collect(HMODULE module, std::vector<Part>& out) {
    for (auto type : {RT_ICON, RT_GROUP_ICON, RT_VERSION})
        if (!EnumResourceNamesW(module, type, AddName, reinterpret_cast<LONG_PTR>(&out))) return false;
    return true;
}

int wmain(int argc, wchar_t** argv) {
    if (argc != 2) return 1;
    HMODULE source = GetModuleHandleW(nullptr);
    HMODULE player = LoadLibraryExW(argv[1], nullptr, LOAD_LIBRARY_AS_DATAFILE_EXCLUSIVE);
    if (!player) return 2;
    std::vector<Part> original, brand;
    bool ok = Collect(player, original) && Collect(source, brand);
    FreeLibrary(player);
    if (!ok) return 3;

    HANDLE update = BeginUpdateResourceW(argv[1], FALSE);
    if (!update) return 4;
    for (auto p : original) {
        if (std::find(brand.begin(), brand.end(), p) == brand.end())
            ok = ok && UpdateResourceW(update, p.type, p.name, p.language, nullptr, 0);
    }
    for (auto p : brand) {
        HRSRC entry = FindResourceExW(source, p.type, p.name, p.language);
        DWORD size = SizeofResource(source, entry);
        void* data = LockResource(LoadResource(source, entry));
        ok = ok && data && size && UpdateResourceW(update, p.type, p.name, p.language, data, size);
    }
    return EndUpdateResourceW(update, !ok) && ok ? 0 : 5;
}
