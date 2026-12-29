using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using TerraFX.Interop.DirectX;
using CameraManager = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager;

namespace JolieAuras;

// Distance de ce que le jeu a dessiné en chaque point de l'écran (son image de profondeur).
// La carte graphique en fait une copie, lue une ou deux images plus tard : le jeu n'attend jamais.
public sealed unsafe class DepthView : IDisposable
{
    private ID3D11Texture2D* copy;
    private D3D11_TEXTURE2D_DESC shape; // de l'image du jeu
    private ID3D11DeviceContext* context;
    private bool asked;
    private byte* rows;
    private uint pitch;
    private Vector2 used; // part de l'image vraiment dessinée, en pixels
    private float near, m33, m34, m43;

    // Prêt à être lu jusqu'à End. Faux : rien de nouveau à cette image.
    public bool Begin()
    {
        var targets = RenderTargetManager.Instance();
        var camera = CameraManager.Instance() is var cameras && cameras != null && cameras->GetActiveCamera() != null ? cameras->GetActiveCamera()->SceneCamera.RenderCamera : null;
        if (targets == null || targets->DepthStencil == null || camera == null) return false;
        var depth = targets->DepthStencil;
        // Avec DLSS ou FSR, le jeu ne dessine que dans le coin de l'image, à une taille qui varie.
        used = new Vector2(depth->ActualWidth, depth->ActualHeight);
        float tall = targets->RenderHeight;
        if (tall >= 100 && tall < used.Y && targets->Resolution_Height > 0) used = new Vector2(MathF.Round(tall * targets->Resolution_Width / targets->Resolution_Height), tall);
        var p = camera->ProjectionMatrix;
        (near, m33, m34, m43) = (camera->NearPlane, p.M33, p.M34, p.M43);
        return Begin((ID3D11Texture2D*)depth->D3D11Texture2D);
    }

    internal bool Begin(ID3D11Texture2D* source)
    {
        if (source == null || !Prepare(source)) return false;
        if (asked)
        {
            D3D11_MAPPED_SUBRESOURCE mapped;
            // Sans attendre : tant que la copie n'est pas finie, on garde ce qu'on savait.
            if (context->Map((ID3D11Resource*)copy, 0, D3D11_MAP.D3D11_MAP_READ, (uint)D3D11_MAP_FLAG.D3D11_MAP_FLAG_DO_NOT_WAIT, &mapped).FAILED) return false;
            rows = (byte*)mapped.pData;
            pitch = mapped.RowPitch;
            return rows != null;
        }

        context->CopyResource((ID3D11Resource*)copy, (ID3D11Resource*)source);
        asked = true;
        return false;
    }

    // Fin de la lecture : la copie suivante partira à la prochaine image.
    public void End()
    {
        if (rows == null) return;
        context->Unmap((ID3D11Resource*)copy, 0);
        rows = null;
        asked = false;
    }

    // Valeur brute à cette place de l'écran (de 0 à 1 dans les deux sens).
    internal float? Raw(Vector2 part)
    {
        if (rows == null || part.X < 0 || part.Y < 0 || part.X >= 1 || part.Y >= 1) return null;
        var x = Math.Min((uint)(part.X * used.X), shape.Width - 1);
        var y = Math.Min((uint)(part.Y * used.Y), shape.Height - 1);
        var line = rows + (long)y * pitch;
        return Size(shape.Format) == 8 ? *(float*)(line + x * 8)
            : shape.Format is DXGI_FORMAT.DXGI_FORMAT_R32_TYPELESS or DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT ? *(float*)(line + x * 4)
            : (*(uint*)(line + x * 4) & 0xFFFFFF) / 16777215f;
    }

    // Distance, dans la direction du regard, de ce qui est dessiné là.
    public float? Distance(Vector2 part) => Raw(part) is { } raw ? Away(raw, near, m33, m34, m43) : null;

    internal static float Away(float raw, float near, float m33, float m34, float m43)
    {
        float From(float d) => MathF.Abs(d * m34 - m33) < 1e-9f ? float.MaxValue : MathF.Abs(m43 / (d * m34 - m33));
        // Le jeu compte à l'envers : 1 au plus près, 0 à l'infini. Matrice inattendue : la formule simple.
        if (near > 0 && MathF.Abs(From(1) - near) < near * 0.1f) return From(raw);
        return raw <= 1e-9f ? float.MaxValue : near / raw;
    }

    public string About => $"format {shape.Format}, {shape.Width}x{shape.Height}, dessiné {used.X}x{used.Y}, près {near}, matrice {m33} {m34} {m43}";

    private static int Size(DXGI_FORMAT format) => format switch
    {
        DXGI_FORMAT.DXGI_FORMAT_R32G8X24_TYPELESS or DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT_S8X24_UINT => 8,
        DXGI_FORMAT.DXGI_FORMAT_R24G8_TYPELESS or DXGI_FORMAT.DXGI_FORMAT_D24_UNORM_S8_UINT or DXGI_FORMAT.DXGI_FORMAT_R32_TYPELESS or DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT => 4,
        _ => 0,
    };

    // Image où copier, refaite quand celle du jeu change de taille ou de format.
    private bool Prepare(ID3D11Texture2D* source)
    {
        D3D11_TEXTURE2D_DESC now;
        source->GetDesc(&now);
        if (Size(now.Format) == 0 || now.SampleDesc.Count != 1 || now.ArraySize != 1 || now.MipLevels != 1) { shape = now; return false; }
        if (copy != null && now.Width == shape.Width && now.Height == shape.Height && now.Format == shape.Format) return true;

        Dispose();
        shape = now;
        ID3D11Device* device;
        source->GetDevice(&device);
        if (device == null) return false;
        ID3D11DeviceContext* found;
        device->GetImmediateContext(&found);
        context = found;
        var wanted = now;
        (wanted.Usage, wanted.BindFlags, wanted.MiscFlags) = (D3D11_USAGE.D3D11_USAGE_STAGING, 0, 0);
        wanted.CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ;
        ID3D11Texture2D* made = null;
        var failed = device->CreateTexture2D(&wanted, null, &made).FAILED;
        device->Release();
        copy = failed ? null : made;
        return copy != null;
    }

    public void Dispose()
    {
        End();
        if (copy != null) copy->Release();
        if (context != null) context->Release();
        copy = null;
        context = null;
        asked = false;
    }
}
