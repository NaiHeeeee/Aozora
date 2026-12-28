// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

// Minimal off-screen SVG renderer for the exporter. Standard input is UTF-8 SVG.
// Standard output is top-down premultiplied BGRA. No window or hardware GPU.
#include <d2d1_3.h>
#include <d3d11.h>
#include <wrl/client.h>
#include <shlwapi.h>
#include <fcntl.h>
#include <io.h>
#include <iostream>
#include <iterator>
#include <string>

using Microsoft::WRL::ComPtr;

static void Check(HRESULT result) {
    if (FAILED(result)) throw result;
}

int main(int argc, char** argv) {
    if (argc != 3) return 1;
    const unsigned w = std::stoul(argv[1]), h = std::stoul(argv[2]);
    _setmode(_fileno(stdin), _O_BINARY);
    _setmode(_fileno(stdout), _O_BINARY);
    std::string svg(std::istreambuf_iterator<char>{std::cin}, {});
    ComPtr<IStream> stream;
    stream.Attach(SHCreateMemStream(reinterpret_cast<const BYTE*>(svg.data()), UINT(svg.size())));
    if (!stream) return 2;
    try {
        ComPtr<ID3D11Device> device;
        Check(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr, 0, D3D11_SDK_VERSION, &device, nullptr, nullptr));
        ComPtr<IDXGIDevice> dxgi;
        Check(device.As(&dxgi));
        ComPtr<ID2D1Device> d2d;
        Check(D2D1CreateDevice(dxgi.Get(), nullptr, &d2d));
        ComPtr<ID2D1DeviceContext> base;
        Check(d2d->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS_NONE, &base));
        ComPtr<ID2D1DeviceContext5> context;
        Check(base.As(&context));
        ComPtr<ID2D1SvgDocument> document;
        Check(context->CreateSvgDocument(stream.Get(), D2D1::SizeF(float(w), float(h)), &document));

        auto format = D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED);
        auto targetFlags = D2D1::BitmapProperties1(D2D1_BITMAP_OPTIONS_TARGET, format);
        auto readFlags = D2D1::BitmapProperties1(
            D2D1_BITMAP_OPTIONS_CPU_READ | D2D1_BITMAP_OPTIONS_CANNOT_DRAW, format);
        ComPtr<ID2D1Bitmap1> target, read;
        Check(context->CreateBitmap({w, h}, nullptr, 0, &targetFlags, &target));
        Check(context->CreateBitmap({w, h}, nullptr, 0, &readFlags, &read));
        context->SetTarget(target.Get());
        context->BeginDraw();
        context->Clear(D2D1::ColorF(0u, 0.f));
        context->DrawSvgDocument(document.Get());
        Check(context->EndDraw());
        context->SetTarget(nullptr);
        Check(read->CopyFromBitmap(nullptr, target.Get(), nullptr));
        D2D1_MAPPED_RECT data{};
        Check(read->Map(D2D1_MAP_OPTIONS_READ, &data));
        for (unsigned y = 0; y < h; ++y)
            std::cout.write(reinterpret_cast<char*>(data.bits + y * data.pitch), w * 4);
        Check(read->Unmap());
        return std::cout.good() ? 0 : 3;
    } catch (HRESULT hr) {
        std::cerr << "Direct2D error 0x" << std::hex << UINT(hr) << '\n';
        return 4;
    }
}
