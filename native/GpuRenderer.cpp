#define WIN32_LEAN_AND_MEAN
#define _WIN32_WINNT 0x0A00
#define WINVER 0x0A00
#define _SILENCE_EXPERIMENTAL_COROUTINE_DEPRECATION_WARNINGS
#include <windows.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi1_2.h>
#include <wrl/client.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstring>

using Microsoft::WRL::ComPtr;

// Windows.Graphics.Capture fallback: DXGI desktop duplication cannot capture a
// monitor scanned out by a different adapter (e.g. hybrid-graphics laptops where
// the iGPU drives the panel while DXGI exposes outputs under the dGPU), which
// reports DXGI_ERROR_UNSUPPORTED from DuplicateOutput. WGC goes through the DWM
// composition layer and is not bound to the scanning adapter.
namespace wgc = winrt::Windows::Graphics::Capture;
namespace wgdx = winrt::Windows::Graphics::DirectX;
namespace wgd3d11 = winrt::Windows::Graphics::DirectX::Direct3D11;

// Interop interfaces declared locally instead of including the SDK interop
// headers: those declare types in the global Windows namespace, which collides
// with the winrt projection depending on include order.
struct __declspec(uuid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"))
    IDirect3DDxgiInterfaceAccess : IUnknown
{
    virtual HRESULT __stdcall GetInterface(REFIID iid, void** p) = 0;
};

struct __declspec(uuid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"))
    IGraphicsCaptureItemInterop : IUnknown
{
    virtual HRESULT __stdcall CreateForWindow(HWND window, REFIID iid, void** result) = 0;
    virtual HRESULT __stdcall CreateForMonitor(HMONITOR monitor, REFIID iid, void** result) = 0;
};

extern "C" HRESULT WINAPI CreateDirect3D11DeviceFromDXGIDevice(IDXGIDevice* dxgiDevice, IInspectable** graphicsDevice);

namespace
{
    const wchar_t* WindowClassName = L"PrivacyApertureGpuOverlay";
    const DWORD WdaExcludeFromCapture = 0x00000011;

    std::atomic<bool> g_running(false);
    std::atomic<bool> g_enabled(false);
    std::atomic<bool> g_fullShield(false);
    std::atomic<bool> g_diagnosticCaptureVisible(false);
    std::atomic<bool> g_testCursorEnabled(false);
    std::atomic<int> g_testCursorX(0);
    std::atomic<int> g_testCursorY(0);
    std::atomic<int> g_radius(180);
    std::atomic<int> g_blurStrength(18);
    std::atomic<int> g_dimPercent(18);
    std::atomic<LONG> g_initializationResult(E_FAIL);
    std::atomic<LONG> g_lastError(S_OK);
    std::atomic<int> g_testCaptureFailures(0);
    std::atomic<unsigned long long> g_capturedFrames(0);
    std::atomic<LONG> g_width(0);
    std::atomic<LONG> g_height(0);
    std::atomic<unsigned long long> g_frames(0);
    std::atomic<unsigned long long> g_totalRenderMicroseconds(0);
    std::atomic<LONG> g_affinityActive(FALSE);
    // 0 = DXGI desktop duplication, 1 = Windows.Graphics.Capture fallback
    std::atomic<int> g_captureMode(0);
    HANDLE g_thread = nullptr;
    HANDLE g_readyEvent = nullptr;
    HWND g_window = nullptr;

    const char* VertexShaderSource = R"(
struct VsOutput
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
};

VsOutput main(uint vertexId : SV_VertexID)
{
    float2 positions[3] = {
        float2(-1.0, -1.0),
        float2(-1.0,  3.0),
        float2( 3.0, -1.0)
    };
    VsOutput output;
    float2 position = positions[vertexId];
    output.position = float4(position, 0.0, 1.0);
    output.uv = float2((position.x + 1.0) * 0.5, (1.0 - position.y) * 0.5);
    return output;
}
)";

    const char* HorizontalShaderSource = R"(
Texture2D SourceTexture : register(t0);
SamplerState LinearSampler : register(s0);

cbuffer Parameters : register(b0)
{
    float2 texel;
    float blurStep;
    float dim;
    float2 cursor;
    float2 radius;
    float fullShield;
    float3 padding;
};

float4 main(float4 position : SV_Position, float2 uv : TEXCOORD0) : SV_Target
{
    float4 color = SourceTexture.Sample(LinearSampler, uv) * 0.227027;
    color += SourceTexture.Sample(LinearSampler, uv + float2(texel.x * blurStep * 1.0, 0)) * 0.1945946;
    color += SourceTexture.Sample(LinearSampler, uv - float2(texel.x * blurStep * 1.0, 0)) * 0.1945946;
    color += SourceTexture.Sample(LinearSampler, uv + float2(texel.x * blurStep * 2.0, 0)) * 0.1216216;
    color += SourceTexture.Sample(LinearSampler, uv - float2(texel.x * blurStep * 2.0, 0)) * 0.1216216;
    color += SourceTexture.Sample(LinearSampler, uv + float2(texel.x * blurStep * 3.0, 0)) * 0.0540540;
    color += SourceTexture.Sample(LinearSampler, uv - float2(texel.x * blurStep * 3.0, 0)) * 0.0540540;
    color += SourceTexture.Sample(LinearSampler, uv + float2(texel.x * blurStep * 4.0, 0)) * 0.0162162;
    color += SourceTexture.Sample(LinearSampler, uv - float2(texel.x * blurStep * 4.0, 0)) * 0.0162162;
    return color;
}
)";

    const char* FinalShaderSource = R"(
Texture2D HorizontalTexture : register(t0);
Texture2D OriginalTexture : register(t1);
SamplerState LinearSampler : register(s0);

cbuffer Parameters : register(b0)
{
    float2 texel;
    float blurStep;
    float dim;
    float2 cursor;
    float2 radius;
    float fullShield;
    float3 padding;
};

float4 main(float4 position : SV_Position, float2 uv : TEXCOORD0) : SV_Target
{
    float4 blurred = HorizontalTexture.Sample(LinearSampler, uv) * 0.227027;
    blurred += HorizontalTexture.Sample(LinearSampler, uv + float2(0, texel.y * blurStep * 1.0)) * 0.1945946;
    blurred += HorizontalTexture.Sample(LinearSampler, uv - float2(0, texel.y * blurStep * 1.0)) * 0.1945946;
    blurred += HorizontalTexture.Sample(LinearSampler, uv + float2(0, texel.y * blurStep * 2.0)) * 0.1216216;
    blurred += HorizontalTexture.Sample(LinearSampler, uv - float2(0, texel.y * blurStep * 2.0)) * 0.1216216;
    blurred += HorizontalTexture.Sample(LinearSampler, uv + float2(0, texel.y * blurStep * 3.0)) * 0.0540540;
    blurred += HorizontalTexture.Sample(LinearSampler, uv - float2(0, texel.y * blurStep * 3.0)) * 0.0540540;
    blurred += HorizontalTexture.Sample(LinearSampler, uv + float2(0, texel.y * blurStep * 4.0)) * 0.0162162;
    blurred += HorizontalTexture.Sample(LinearSampler, uv - float2(0, texel.y * blurStep * 4.0)) * 0.0162162;

    blurred.rgb *= (1.0 - dim);
    if (fullShield > 0.5)
    {
        return float4(blurred.rgb, 1.0);
    }

    float2 normalizedDistance = (uv - cursor) / max(radius, float2(0.0001, 0.0001));
    float distanceFromCursor = length(normalizedDistance);
    float clearAmount = 1.0 - smoothstep(0.88, 1.0, distanceFromCursor);
    float4 original = OriginalTexture.Sample(LinearSampler, uv);
    return lerp(float4(blurred.rgb, 1.0), float4(original.rgb, 1.0), clearAmount);
}
)";

    struct ShaderParameters
    {
        float texel[2];
        float blurStep;
        float dim;
        float cursor[2];
        float radius[2];
        float fullShield;
        float padding[3];
    };

    struct Renderer
    {
        HWND window = nullptr;
        RECT desktopRect = {};
        HMONITOR targetMonitor = nullptr;
        bool useWgcCapture = false;
        wgd3d11::IDirect3DDevice wgcDevice{ nullptr };
        wgc::GraphicsCaptureItem wgcItem{ nullptr };
        wgc::Direct3D11CaptureFramePool wgcPool{ nullptr };
        wgc::GraphicsCaptureSession wgcSession{ nullptr };
        ComPtr<IDXGIFactory1> factory;
        ComPtr<IDXGIAdapter1> adapter;
        ComPtr<IDXGIOutput> output;
        ComPtr<IDXGIOutput1> output1;
        ComPtr<IDXGIOutputDuplication> duplication;
        ComPtr<ID3D11Device> device;
        ComPtr<ID3D11DeviceContext> context;
        ComPtr<IDXGISwapChain> swapChain;
        ComPtr<ID3D11RenderTargetView> backBufferView;
        ComPtr<ID3D11Texture2D> captureTexture;
        ComPtr<ID3D11ShaderResourceView> captureView;
        ComPtr<ID3D11Texture2D> horizontalTexture;
        ComPtr<ID3D11ShaderResourceView> horizontalView;
        ComPtr<ID3D11RenderTargetView> horizontalTarget;
        ComPtr<ID3D11VertexShader> vertexShader;
        ComPtr<ID3D11PixelShader> horizontalShader;
        ComPtr<ID3D11PixelShader> finalShader;
        ComPtr<ID3D11SamplerState> sampler;
        ComPtr<ID3D11Buffer> parameters;
        UINT width = 0;
        UINT height = 0;
        bool hasFrame = false;
        ULONGLONG nextCaptureRetry = 0;
        int simulatedCaptureFailures = 0;

        HRESULT InitializeWindow()
        {
            WNDCLASSEXW windowClass = {};
            windowClass.cbSize = sizeof(windowClass);
            windowClass.hInstance = GetModuleHandleW(nullptr);
            windowClass.lpfnWndProc = WindowProcedure;
            windowClass.lpszClassName = WindowClassName;
            windowClass.hCursor = LoadCursorW(nullptr, IDC_ARROW);
            RegisterClassExW(&windowClass);

            HRESULT result = CreateDXGIFactory1(IID_PPV_ARGS(&factory));
            if (FAILED(result)) return result;
            result = factory->EnumAdapters1(0, &adapter);
            if (FAILED(result)) return result;
            result = adapter->EnumOutputs(0, &output);
            if (FAILED(result)) return result;
            DXGI_OUTPUT_DESC outputDescription = {};
            result = output->GetDesc(&outputDescription);
            if (FAILED(result)) return result;
            desktopRect = outputDescription.DesktopCoordinates;
            targetMonitor = outputDescription.Monitor;
            width = static_cast<UINT>(desktopRect.right - desktopRect.left);
            height = static_cast<UINT>(desktopRect.bottom - desktopRect.top);

            window = CreateWindowExW(
                WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TRANSPARENT,
                WindowClassName,
                L"Privacy Aperture GPU Overlay",
                WS_POPUP,
                desktopRect.left,
                desktopRect.top,
                static_cast<int>(width),
                static_cast<int>(height),
                nullptr,
                nullptr,
                GetModuleHandleW(nullptr),
                nullptr);
            if (!window) return HRESULT_FROM_WIN32(GetLastError());
            if (!SetLayeredWindowAttributes(window, 0, 255, LWA_ALPHA))
            {
                return HRESULT_FROM_WIN32(GetLastError());
            }
            g_window = window;
            g_width.store(static_cast<LONG>(width));
            g_height.store(static_cast<LONG>(height));
            BOOL affinity = SetWindowDisplayAffinity(window, WdaExcludeFromCapture);
            g_affinityActive.store(affinity);
            return S_OK;
        }

        HRESULT InitializeD3D()
        {
            UINT flags = D3D11_CREATE_DEVICE_BGRA_SUPPORT;
            D3D_FEATURE_LEVEL levels[] = {
                D3D_FEATURE_LEVEL_11_1,
                D3D_FEATURE_LEVEL_11_0,
                D3D_FEATURE_LEVEL_10_1
            };
            D3D_FEATURE_LEVEL selected = D3D_FEATURE_LEVEL_11_0;
            HRESULT result = D3D11CreateDevice(
                adapter.Get(),
                D3D_DRIVER_TYPE_UNKNOWN,
                nullptr,
                flags,
                levels,
                ARRAYSIZE(levels),
                D3D11_SDK_VERSION,
                &device,
                &selected,
                &context);
            if (result == E_INVALIDARG)
            {
                result = D3D11CreateDevice(
                    adapter.Get(),
                    D3D_DRIVER_TYPE_UNKNOWN,
                    nullptr,
                    flags,
                    levels + 1,
                    ARRAYSIZE(levels) - 1,
                    D3D11_SDK_VERSION,
                    &device,
                    &selected,
                    &context);
            }
            if (FAILED(result)) return result;

            DXGI_SWAP_CHAIN_DESC swapDescription = {};
            swapDescription.BufferDesc.Width = width;
            swapDescription.BufferDesc.Height = height;
            swapDescription.BufferDesc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            swapDescription.SampleDesc.Count = 1;
            swapDescription.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
            swapDescription.BufferCount = 2;
            swapDescription.OutputWindow = window;
            swapDescription.Windowed = TRUE;
            swapDescription.SwapEffect = DXGI_SWAP_EFFECT_DISCARD;
            result = factory->CreateSwapChain(device.Get(), &swapDescription, &swapChain);
            if (FAILED(result)) return result;
            factory->MakeWindowAssociation(window, DXGI_MWA_NO_ALT_ENTER);

            ComPtr<ID3D11Texture2D> backBuffer;
            result = swapChain->GetBuffer(0, IID_PPV_ARGS(&backBuffer));
            if (FAILED(result)) return result;
            result = device->CreateRenderTargetView(backBuffer.Get(), nullptr, &backBufferView);
            if (FAILED(result)) return result;
            return InitializeShaders();
        }

        HRESULT TryInitializeDxgiDuplication()
        {
            HRESULT result = output.As(&output1);
            if (FAILED(result)) return result;
            return output1->DuplicateOutput(device.Get(), &duplication);
        }

        HRESULT TryInitializeWgcCapture()
        {
            try
            {
                wgcSession = nullptr;
                wgcPool = nullptr;
                wgcItem = nullptr;
                winrt::init_apartment(winrt::apartment_type::multi_threaded);

                ComPtr<IDXGIDevice> dxgiDevice;
                HRESULT result = device.As(&dxgiDevice);
                if (FAILED(result)) return result;
                winrt::com_ptr<::IInspectable> deviceInspectable;
                result = CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.Get(), deviceInspectable.put());
                if (FAILED(result)) return result;
                wgd3d11::IDirect3DDevice captureDevice = deviceInspectable.as<wgd3d11::IDirect3DDevice>();

                auto interop = winrt::get_activation_factory<wgc::GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
                winrt::com_ptr<::IInspectable> itemInspectable;
                result = interop->CreateForMonitor(targetMonitor, winrt::guid_of<wgc::GraphicsCaptureItem>(), itemInspectable.put_void());
                if (FAILED(result)) return result;
                wgcItem = itemInspectable.as<wgc::GraphicsCaptureItem>();
                wgcDevice = captureDevice;

                wgcPool = wgc::Direct3D11CaptureFramePool::Create(
                    captureDevice,
                    wgdx::DirectXPixelFormat::B8G8R8A8UIntNormalized,
                    2,
                    wgcItem.Size());
                wgcSession = wgcPool.CreateCaptureSession(wgcItem);
                try { wgcSession.IsCursorCaptureEnabled(false); } catch (...) {}
                try { wgcSession.IsBorderRequired(false); } catch (...) {}
                wgcSession.StartCapture();
                useWgcCapture = true;
                return S_OK;
            }
            catch (winrt::hresult_error& error)
            {
                return static_cast<HRESULT>(error.code().value);
            }
            catch (...)
            {
                return E_FAIL;
            }
        }

        HRESULT InitializeShaders()
        {
            UINT compileFlags = D3DCOMPILE_ENABLE_STRICTNESS | D3DCOMPILE_OPTIMIZATION_LEVEL3;
            ComPtr<ID3DBlob> vertexBlob;
            ComPtr<ID3DBlob> horizontalBlob;
            ComPtr<ID3DBlob> finalBlob;
            ComPtr<ID3DBlob> errors;
            HRESULT result = D3DCompile(VertexShaderSource, strlen(VertexShaderSource), nullptr, nullptr, nullptr,
                "main", "vs_5_0", compileFlags, 0, &vertexBlob, &errors);
            if (FAILED(result)) return result;
            result = D3DCompile(HorizontalShaderSource, strlen(HorizontalShaderSource), nullptr, nullptr, nullptr,
                "main", "ps_5_0", compileFlags, 0, &horizontalBlob, &errors);
            if (FAILED(result)) return result;
            result = D3DCompile(FinalShaderSource, strlen(FinalShaderSource), nullptr, nullptr, nullptr,
                "main", "ps_5_0", compileFlags, 0, &finalBlob, &errors);
            if (FAILED(result)) return result;

            result = device->CreateVertexShader(vertexBlob->GetBufferPointer(), vertexBlob->GetBufferSize(), nullptr, &vertexShader);
            if (FAILED(result)) return result;
            result = device->CreatePixelShader(horizontalBlob->GetBufferPointer(), horizontalBlob->GetBufferSize(), nullptr, &horizontalShader);
            if (FAILED(result)) return result;
            result = device->CreatePixelShader(finalBlob->GetBufferPointer(), finalBlob->GetBufferSize(), nullptr, &finalShader);
            if (FAILED(result)) return result;

            D3D11_SAMPLER_DESC samplerDescription = {};
            samplerDescription.Filter = D3D11_FILTER_MIN_MAG_MIP_LINEAR;
            samplerDescription.AddressU = D3D11_TEXTURE_ADDRESS_CLAMP;
            samplerDescription.AddressV = D3D11_TEXTURE_ADDRESS_CLAMP;
            samplerDescription.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
            samplerDescription.MaxLOD = D3D11_FLOAT32_MAX;
            result = device->CreateSamplerState(&samplerDescription, &sampler);
            if (FAILED(result)) return result;

            D3D11_BUFFER_DESC bufferDescription = {};
            bufferDescription.ByteWidth = sizeof(ShaderParameters);
            bufferDescription.Usage = D3D11_USAGE_DYNAMIC;
            bufferDescription.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
            bufferDescription.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
            return device->CreateBuffer(&bufferDescription, nullptr, &parameters);
        }

        HRESULT EnsureFrameResources(ID3D11Texture2D* source)
        {
            D3D11_TEXTURE2D_DESC sourceDescription = {};
            source->GetDesc(&sourceDescription);
            if (captureTexture && sourceDescription.Width == width && sourceDescription.Height == height)
            {
                return S_OK;
            }

            captureTexture.Reset();
            captureView.Reset();
            horizontalTexture.Reset();
            horizontalView.Reset();
            horizontalTarget.Reset();

            D3D11_TEXTURE2D_DESC textureDescription = sourceDescription;
            textureDescription.Usage = D3D11_USAGE_DEFAULT;
            textureDescription.BindFlags = D3D11_BIND_SHADER_RESOURCE;
            textureDescription.CPUAccessFlags = 0;
            textureDescription.MiscFlags = 0;
            textureDescription.MipLevels = 1;
            textureDescription.ArraySize = 1;
            HRESULT result = device->CreateTexture2D(&textureDescription, nullptr, &captureTexture);
            if (FAILED(result)) return result;
            result = device->CreateShaderResourceView(captureTexture.Get(), nullptr, &captureView);
            if (FAILED(result)) return result;

            textureDescription.BindFlags = D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_RENDER_TARGET;
            result = device->CreateTexture2D(&textureDescription, nullptr, &horizontalTexture);
            if (FAILED(result)) return result;
            result = device->CreateShaderResourceView(horizontalTexture.Get(), nullptr, &horizontalView);
            if (FAILED(result)) return result;
            return device->CreateRenderTargetView(horizontalTexture.Get(), nullptr, &horizontalTarget);
        }

        HRESULT AcquireFrame()
        {
            return useWgcCapture ? AcquireFrameWgc() : AcquireFrameDxgi();
        }

        HRESULT AcquireFrameWgc()
        {
            try
            {
                wgc::Direct3D11CaptureFrame frame = wgcPool.TryGetNextFrame();
                if (!frame) return S_FALSE;

                winrt::Windows::Graphics::SizeInt32 contentSize = frame.ContentSize();
                if (contentSize.Width != static_cast<int>(width) || contentSize.Height != static_cast<int>(height))
                {
                    wgcPool.Recreate(wgcDevice, wgdx::DirectXPixelFormat::B8G8R8A8UIntNormalized, 2, contentSize);
                }

                wgd3d11::IDirect3DSurface surface = frame.Surface();
                ComPtr<IDirect3DDxgiInterfaceAccess> access;
                HRESULT result = static_cast<::IUnknown*>(winrt::get_unknown(surface))->QueryInterface(
                    __uuidof(IDirect3DDxgiInterfaceAccess), (void**)access.ReleaseAndGetAddressOf());
                ComPtr<ID3D11Texture2D> frameTexture;
                if (SUCCEEDED(result))
                {
                    result = access->GetInterface(__uuidof(ID3D11Texture2D), (void**)frameTexture.GetAddressOf());
                }
                if (SUCCEEDED(result))
                {
                    result = EnsureFrameResources(frameTexture.Get());
                }
                if (SUCCEEDED(result))
                {
                    context->CopyResource(captureTexture.Get(), frameTexture.Get());
                    hasFrame = true;
                    ++g_capturedFrames;
                }
                return result;
            }
            catch (winrt::hresult_error& error)
            {
                return static_cast<HRESULT>(error.code().value);
            }
            catch (...)
            {
                return E_FAIL;
            }
        }

        HRESULT AcquireFrameDxgi()
        {
            int requestedFailures = g_testCaptureFailures.exchange(0);
            if (requestedFailures > 0)
            {
                duplication.Reset();
                simulatedCaptureFailures = requestedFailures;
                nextCaptureRetry = 0;
            }
            // The secure desktop may reject duplication for the entire lock period.
            // Keep the last blurred frame and retry without touching a null COM object.
            if (!duplication)
            {
                if (GetTickCount64() < nextCaptureRetry)
                {
                    Sleep(16);
                    return S_FALSE;
                }
                HRESULT recovery;
                if (simulatedCaptureFailures > 0)
                {
                    --simulatedCaptureFailures;
                    recovery = E_ACCESSDENIED;
                }
                else
                {
                    recovery = output1->DuplicateOutput(device.Get(), &duplication);
                }
                if (FAILED(recovery))
                {
                    duplication.Reset();
                    nextCaptureRetry = GetTickCount64() + 500;
                    return recovery;
                }
                nextCaptureRetry = 0;
                SetWindowPos(window, HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            DXGI_OUTDUPL_FRAME_INFO frameInfo = {};
            ComPtr<IDXGIResource> desktopResource;
            HRESULT result = duplication->AcquireNextFrame(16, &frameInfo, &desktopResource);
            if (result == DXGI_ERROR_WAIT_TIMEOUT) return S_FALSE;
            if (result == DXGI_ERROR_ACCESS_LOST || result == DXGI_ERROR_SESSION_DISCONNECTED)
            {
                duplication.Reset();
                nextCaptureRetry = GetTickCount64() + 500;
                return result;
            }
            if (FAILED(result)) return result;

            ComPtr<ID3D11Texture2D> desktopTexture;
            result = desktopResource.As(&desktopTexture);
            if (SUCCEEDED(result))
            {
                result = EnsureFrameResources(desktopTexture.Get());
            }
            if (SUCCEEDED(result))
            {
                context->CopyResource(captureTexture.Get(), desktopTexture.Get());
                hasFrame = true;
                ++g_capturedFrames;
            }
            duplication->ReleaseFrame();
            return result;
        }

        void UpdateParameters()
        {
            ShaderParameters values = {};
            values.texel[0] = 1.0f / static_cast<float>(width);
            values.texel[1] = 1.0f / static_cast<float>(height);
            int blurStrength = g_blurStrength.load();
            values.blurStep = blurStrength == 0
                ? 0.0f
                : 1.0f + static_cast<float>(blurStrength) * 0.45f;
            values.dim = static_cast<float>(g_dimPercent.load()) / 100.0f;

            float cursorX;
            float cursorY;
            if (g_testCursorEnabled.load())
            {
                cursorX = static_cast<float>(g_testCursorX.load());
                cursorY = static_cast<float>(g_testCursorY.load());
            }
            else
            {
                POINT cursor = {};
                GetCursorPos(&cursor);
                cursorX = static_cast<float>(cursor.x - desktopRect.left);
                cursorY = static_cast<float>(cursor.y - desktopRect.top);
            }
            values.cursor[0] = cursorX / static_cast<float>(width);
            values.cursor[1] = cursorY / static_cast<float>(height);
            float radius = static_cast<float>(g_radius.load());
            values.radius[0] = radius / static_cast<float>(width);
            values.radius[1] = (radius * 0.72f) / static_cast<float>(height);
            values.fullShield = g_fullShield.load() ? 1.0f : 0.0f;

            D3D11_MAPPED_SUBRESOURCE mapped = {};
            if (SUCCEEDED(context->Map(parameters.Get(), 0, D3D11_MAP_WRITE_DISCARD, 0, &mapped)))
            {
                memcpy(mapped.pData, &values, sizeof(values));
                context->Unmap(parameters.Get(), 0);
            }
        }

        HRESULT Render()
        {
            if (!hasFrame) return S_FALSE;
            auto start = std::chrono::high_resolution_clock::now();
            UpdateParameters();

            D3D11_VIEWPORT viewport = {};
            viewport.Width = static_cast<float>(width);
            viewport.Height = static_cast<float>(height);
            viewport.MinDepth = 0.0f;
            viewport.MaxDepth = 1.0f;
            context->RSSetViewports(1, &viewport);
            context->IASetInputLayout(nullptr);
            context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
            context->VSSetShader(vertexShader.Get(), nullptr, 0);
            context->PSSetSamplers(0, 1, sampler.GetAddressOf());
            context->PSSetConstantBuffers(0, 1, parameters.GetAddressOf());

            ID3D11ShaderResourceView* sourceView = captureView.Get();
            context->OMSetRenderTargets(1, horizontalTarget.GetAddressOf(), nullptr);
            context->PSSetShader(horizontalShader.Get(), nullptr, 0);
            context->PSSetShaderResources(0, 1, &sourceView);
            context->Draw(3, 0);
            ID3D11ShaderResourceView* nullViews[2] = { nullptr, nullptr };
            context->PSSetShaderResources(0, 2, nullViews);

            ID3D11ShaderResourceView* finalViews[2] = { horizontalView.Get(), captureView.Get() };
            context->OMSetRenderTargets(1, backBufferView.GetAddressOf(), nullptr);
            context->PSSetShader(finalShader.Get(), nullptr, 0);
            context->PSSetShaderResources(0, 2, finalViews);
            context->Draw(3, 0);
            context->PSSetShaderResources(0, 2, nullViews);
            HRESULT result = swapChain->Present(1, 0);

            auto end = std::chrono::high_resolution_clock::now();
            auto microseconds = std::chrono::duration_cast<std::chrono::microseconds>(end - start).count();
            g_totalRenderMicroseconds.fetch_add(static_cast<unsigned long long>(microseconds));
            g_frames.fetch_add(1);
            return result;
        }

        void Shutdown()
        {
            if (wgcSession)
            {
                try { wgcSession.Close(); } catch (...) {}
                wgcSession = nullptr;
            }
            if (wgcPool)
            {
                try { wgcPool.Close(); } catch (...) {}
                wgcPool = nullptr;
            }
            wgcItem = nullptr;
            wgcDevice = nullptr;
            if (context) context->ClearState();
            if (window)
            {
                ShowWindow(window, SW_HIDE);
                DestroyWindow(window);
                window = nullptr;
                g_window = nullptr;
            }
        }

        static LRESULT CALLBACK WindowProcedure(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
        {
            if (message == WM_NCHITTEST) return HTTRANSPARENT;
            if (message == WM_MOUSEACTIVATE) return MA_NOACTIVATE;
            if (message == WM_ERASEBKGND) return 1;
            return DefWindowProcW(window, message, wParam, lParam);
        }
    };

    DWORD WINAPI RendererThread(void*)
    {
        Renderer renderer;
        HRESULT result = renderer.InitializeWindow();
        if (SUCCEEDED(result)) result = renderer.InitializeD3D();
        if (SUCCEEDED(result))
        {
            // Prefer DXGI duplication; fall back to WGC when the primary output
            // rejects duplication (hybrid-graphics scanout, redirected outputs).
            result = renderer.TryInitializeDxgiDuplication();
            if (SUCCEEDED(result))
            {
                g_captureMode.store(0);
            }
            else
            {
                result = renderer.TryInitializeWgcCapture();
                if (FAILED(result))
                {
                    // First-run initialization can transiently fail (e.g. real-time
                    // AV scanning a freshly written binary); retry once before
                    // giving up.
                    Sleep(400);
                    result = renderer.TryInitializeWgcCapture();
                }
                if (SUCCEEDED(result)) g_captureMode.store(1);
            }
        }
        g_initializationResult.store(result);
        g_lastError.store(result);
        SetEvent(g_readyEvent);
        if (FAILED(result))
        {
            renderer.Shutdown();
            return 1;
        }

        bool shown = false;
        bool diagnosticVisible = false;
        while (g_running.load())
        {
            MSG message = {};
            while (PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE))
            {
                TranslateMessage(&message);
                DispatchMessageW(&message);
            }

            bool enabled = g_enabled.load();
            if (enabled != shown)
            {
                shown = enabled;
                ShowWindow(renderer.window, shown ? SW_SHOWNOACTIVATE : SW_HIDE);
                if (shown)
                {
                    SetWindowPos(renderer.window, HWND_TOPMOST, renderer.desktopRect.left, renderer.desktopRect.top,
                        static_cast<int>(renderer.width), static_cast<int>(renderer.height), SWP_NOACTIVATE | SWP_SHOWWINDOW);
                }
            }
            if (!enabled)
            {
                Sleep(20);
                continue;
            }

            bool requestedDiagnosticVisibility = g_diagnosticCaptureVisible.load();
            if (requestedDiagnosticVisibility != diagnosticVisible)
            {
                diagnosticVisible = requestedDiagnosticVisibility;
                BOOL affinity = SetWindowDisplayAffinity(
                    renderer.window,
                    diagnosticVisible ? WDA_NONE : WdaExcludeFromCapture);
                g_affinityActive.store(diagnosticVisible ? FALSE : affinity);
            }

            if (!diagnosticVisible)
            {
                HRESULT captureResult = renderer.AcquireFrame();
                if (FAILED(captureResult)) g_lastError.store(captureResult);
                else if (captureResult == S_OK) g_lastError.store(S_OK);
            }
            HRESULT renderResult = renderer.Render();
            if (FAILED(renderResult)) g_lastError.store(renderResult);
            if (diagnosticVisible) Sleep(16);
        }

        renderer.Shutdown();
        return 0;
    }
}

extern "C"
{
    struct RendererStats
    {
        int initialized;
        int displayAffinityActive;
        int lastError;
        int width;
        int height;
        unsigned long long frames;
        double averageRenderMilliseconds;
        int captureMode;
    };

    __declspec(dllexport) BOOL __stdcall RendererStart()
    {
        if (g_running.exchange(true)) return TRUE;
        g_initializationResult.store(E_FAIL);
        g_lastError.store(S_OK);
        g_frames.store(0);
        g_totalRenderMicroseconds.store(0);
        g_readyEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        if (!g_readyEvent)
        {
            g_running.store(false);
            return FALSE;
        }
        g_thread = CreateThread(nullptr, 0, RendererThread, nullptr, 0, nullptr);
        if (!g_thread)
        {
            CloseHandle(g_readyEvent);
            g_readyEvent = nullptr;
            g_running.store(false);
            return FALSE;
        }
        DWORD waitResult = WaitForSingleObject(g_readyEvent, 10000);
        BOOL success = waitResult == WAIT_OBJECT_0 && SUCCEEDED(g_initializationResult.load());
        if (!success)
        {
            g_running.store(false);
            WaitForSingleObject(g_thread, 5000);
            CloseHandle(g_thread);
            g_thread = nullptr;
            CloseHandle(g_readyEvent);
            g_readyEvent = nullptr;
        }
        return success;
    }

    __declspec(dllexport) void __stdcall RendererStop()
    {
        if (!g_running.exchange(false)) return;
        if (g_thread)
        {
            WaitForSingleObject(g_thread, 5000);
            CloseHandle(g_thread);
            g_thread = nullptr;
        }
        if (g_readyEvent)
        {
            CloseHandle(g_readyEvent);
            g_readyEvent = nullptr;
        }
    }

    __declspec(dllexport) void __stdcall RendererSetState(
        BOOL enabled,
        BOOL fullShield,
        int radius,
        int blurStrength,
        int dimPercent)
    {
        g_enabled.store(enabled != FALSE);
        g_fullShield.store(fullShield != FALSE);
        g_radius.store(max(70, min(520, radius)));
        g_blurStrength.store(max(0, min(30, blurStrength)));
        g_dimPercent.store(max(0, min(70, dimPercent)));
    }

    __declspec(dllexport) void __stdcall RendererSetTestCursor(BOOL enabled, int x, int y)
    {
        g_testCursorX.store(x);
        g_testCursorY.store(y);
        g_testCursorEnabled.store(enabled != FALSE);
    }

    __declspec(dllexport) void __stdcall RendererSetDiagnosticCaptureVisible(BOOL visible)
    {
        g_diagnosticCaptureVisible.store(visible != FALSE);
    }

    __declspec(dllexport) void __stdcall RendererResetStats()
    {
        g_frames.store(0);
        g_totalRenderMicroseconds.store(0);
    }

    __declspec(dllexport) void __stdcall RendererSimulateCaptureLoss(int failedRetries)
    {
        g_testCaptureFailures.store(failedRetries > 0 ? failedRetries : 1);
    }

    __declspec(dllexport) unsigned long long __stdcall RendererGetCapturedFrames()
    {
        return g_capturedFrames.load();
    }

    __declspec(dllexport) void __stdcall RendererGetStats(RendererStats* stats)
    {
        if (!stats) return;
        unsigned long long frames = g_frames.load();
        stats->initialized = SUCCEEDED(g_initializationResult.load()) ? 1 : 0;
        stats->displayAffinityActive = g_affinityActive.load();
        stats->lastError = g_lastError.load();
        stats->width = g_width.load();
        stats->height = g_height.load();
        stats->frames = frames;
        stats->averageRenderMilliseconds = frames == 0
            ? 0.0
            : static_cast<double>(g_totalRenderMicroseconds.load()) / static_cast<double>(frames) / 1000.0;
        stats->captureMode = g_captureMode.load();
    }
}
