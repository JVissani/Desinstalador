using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Desinstalador.Core.Programas;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Desinstalador.UI.Controles;

/// <summary>
/// Extrai o ícone de um programa (.exe, .dll, .ico) a partir do valor <c>DisplayIcon</c> e o entrega como imagem da tela.
/// </summary>
/// <remarks>
/// - Só LÊ o arquivo do ícone; nada é gravado no disco nem no registro.
/// - A extração (Win32) roda fora da thread da tela, com no máximo 4 ao mesmo tempo, para a rolagem não travar.
/// - Cache por valor de DisplayIcon: vários programas costumam apontar para o mesmo arquivo e a lista é recriada ao filtrar.
/// - Qualquer falha devolve <c>null</c>, e a tela mostra o ícone genérico.
/// </remarks>
internal static class ServicoIcones
{
    /// <summary>48 px: nítido quando exibido em 32 DIP com escala de 150%.</summary>
    private const int TamanhoPixels = 48;

    // Acessado só pela thread da tela (quem chama ObterAsync é o controle), por isso não precisa de trava.
    private static readonly Dictionary<string, Task<ImageSource?>> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Simultaneos = new(4);

    /// <summary>Deve ser chamado na thread da tela (a imagem é criada nela).</summary>
    public static Task<ImageSource?> ObterAsync(string? displayIcon)
    {
        if (string.IsNullOrWhiteSpace(displayIcon))
        {
            return Task.FromResult<ImageSource?>(null);
        }

        if (!Cache.TryGetValue(displayIcon, out var tarefa))
        {
            tarefa = CarregarAsync(displayIcon);
            Cache[displayIcon] = tarefa;
        }

        return tarefa;
    }

    private static async Task<ImageSource?> CarregarAsync(string displayIcon)
    {
        var referencia = ReferenciaIcone.Interpretar(displayIcon);
        if (referencia is null)
        {
            return null;
        }

        PixelsIcone? pixels;
        try
        {
            pixels = await Task.Run(async () =>
            {
                await Simultaneos.WaitAsync().ConfigureAwait(false);
                try
                {
                    return File.Exists(referencia.Caminho) ? Extrair(referencia) : null;
                }
                finally
                {
                    Simultaneos.Release();
                }
            });
        }
        catch (Exception)
        {
            return null;
        }

        if (pixels is null)
        {
            return null;
        }

        // De volta à thread da tela (o await acima retoma no contexto dela): cria a imagem.
        try
        {
            var imagem = new WriteableBitmap(pixels.Largura, pixels.Altura);
            using (var fluxo = imagem.PixelBuffer.AsStream())
            {
                fluxo.Write(pixels.Bgra, 0, pixels.Bgra.Length);
            }

            imagem.Invalidate();
            return imagem;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private sealed record PixelsIcone(int Largura, int Altura, byte[] Bgra);

    /// <summary>Lê o HICON do arquivo e o converte em BGRA pré-multiplicado (formato do WriteableBitmap).</summary>
    private static PixelsIcone? Extrair(ReferenciaIcone referencia)
    {
        var icone = IntPtr.Zero;
        try
        {
            var tamanhos = (uint)((16 << 16) | TamanhoPixels); // palavra alta = pequeno, baixa = grande
            if (Nativo.SHDefExtractIconW(referencia.Caminho, referencia.Indice, 0, out icone, out var pequeno, tamanhos) != 0
                || icone == IntPtr.Zero)
            {
                Nativo.Destruir(icone);
                Nativo.Destruir(pequeno);
                icone = IntPtr.Zero;

                // Segunda tentativa com a API clássica (tamanho padrão do sistema).
                if (Nativo.ExtractIconExW(referencia.Caminho, referencia.Indice, out icone, out pequeno, 1) == 0 || icone == IntPtr.Zero)
                {
                    Nativo.Destruir(pequeno);
                    return null;
                }
            }

            Nativo.Destruir(pequeno);
            return ConverterParaPixels(icone);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            Nativo.Destruir(icone);
        }
    }

    private static PixelsIcone? ConverterParaPixels(IntPtr icone)
    {
        if (!Nativo.GetIconInfo(icone, out var info))
        {
            return null;
        }

        var dc = Nativo.GetDC(IntPtr.Zero);
        try
        {
            // Ícone monocromático (sem bitmap de cor): raro; fica com o genérico.
            if (info.hbmColor == IntPtr.Zero
                || Nativo.GetObjectW(info.hbmColor, Marshal.SizeOf<Nativo.BITMAP>(), out var bmp) == 0
                || bmp.bmWidth <= 0 || bmp.bmHeight <= 0 || bmp.bmWidth > 256 || bmp.bmHeight > 256)
            {
                return null;
            }

            int largura = bmp.bmWidth, altura = bmp.bmHeight;
            var cor = LerBits(dc, info.hbmColor, largura, altura);
            if (cor is null)
            {
                return null;
            }

            var temAlfa = false;
            for (var i = 3; i < cor.Length; i += 4)
            {
                if (cor[i] != 0)
                {
                    temAlfa = true;
                    break;
                }
            }

            if (!temAlfa)
            {
                // Ícones antigos não têm canal alfa: a transparência vem da máscara (branco = transparente).
                var mascara = info.hbmMask != IntPtr.Zero ? LerBits(dc, info.hbmMask, largura, altura) : null;
                for (var i = 0; i < cor.Length; i += 4)
                {
                    cor[i + 3] = mascara is not null && mascara[i] != 0 ? (byte)0 : (byte)255;
                }
            }

            // WriteableBitmap espera alfa pré-multiplicado.
            for (var i = 0; i < cor.Length; i += 4)
            {
                var a = cor[i + 3];
                if (a == 255)
                {
                    continue;
                }

                cor[i] = (byte)(cor[i] * a / 255);
                cor[i + 1] = (byte)(cor[i + 1] * a / 255);
                cor[i + 2] = (byte)(cor[i + 2] * a / 255);
            }

            return new PixelsIcone(largura, altura, cor);
        }
        finally
        {
            Nativo.ReleaseDC(IntPtr.Zero, dc);
            if (info.hbmColor != IntPtr.Zero)
            {
                Nativo.DeleteObject(info.hbmColor);
            }

            if (info.hbmMask != IntPtr.Zero)
            {
                Nativo.DeleteObject(info.hbmMask);
            }
        }
    }

    /// <summary>Copia o bitmap como 32 bits, de cima para baixo (altura negativa), na ordem B, G, R, A.</summary>
    private static byte[]? LerBits(IntPtr dc, IntPtr bitmap, int largura, int altura)
    {
        var cabecalho = new Nativo.BITMAPINFO
        {
            biSize = (uint)Marshal.SizeOf<Nativo.BITMAPINFOHEADER>(),
            biWidth = largura,
            biHeight = -altura,
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0, // BI_RGB
            bmiColors = new uint[256],
        };

        var bits = new byte[largura * altura * 4];
        return Nativo.GetDIBits(dc, bitmap, 0, (uint)altura, bits, ref cabecalho, 0) == altura ? bits : null;
    }

    private static class Nativo
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHDefExtractIconW(string pszIconFile, int iIndex, uint uFlags, out IntPtr phiconLarge, out IntPtr phiconSmall, uint nIconSize);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern uint ExtractIconExW(string lpszFile, int nIconIndex, out IntPtr phiconLarge, out IntPtr phiconSmall, uint nIcons);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern int GetObjectW(IntPtr h, int c, out BITMAP pv);

        [DllImport("gdi32.dll")]
        public static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint cLines, [Out] byte[] lpvBits, ref BITMAPINFO lpbmi, uint usage);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeleteObject(IntPtr ho);

        public static void Destruir(IntPtr icone)
        {
            if (icone != IntPtr.Zero)
            {
                DestroyIcon(icone);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ICONINFO
        {
            [MarshalAs(UnmanagedType.Bool)]
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAP
        {
            public int bmType;
            public int bmWidth;
            public int bmHeight;
            public int bmWidthBytes;
            public ushort bmPlanes;
            public ushort bmBitsPixel;
            public IntPtr bmBits;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        /// <summary>Cabeçalho + espaço de sobra para a tabela de cores (o GetDIBits pode escrever nela).</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public uint[] bmiColors;
        }
    }
}
