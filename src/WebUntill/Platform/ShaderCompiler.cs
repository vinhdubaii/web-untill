using System.Runtime.InteropServices;
using System.Text;

namespace WebUntill;

/// <summary>
/// Compiles HLSL with the Direct3D compiler that is part of Windows,
/// so the build needs no extra shader step and no Windows SDK tools.
/// </summary>
public static class ShaderCompiler
{
    private const uint OptimizationLevel3 = 1u << 15;

    [ComImport]
    [Guid("8BA5FB08-5195-40E2-AC58-0D989C3A0102")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ID3DBlob
    {
        [PreserveSig] IntPtr GetBufferPointer();
        [PreserveSig] nuint GetBufferSize();
    }

    [DllImport("d3dcompiler_47.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int D3DCompile(
        byte[] source, nuint sourceSize,
        [MarshalAs(UnmanagedType.LPStr)] string sourceName,
        IntPtr defines, IntPtr include,
        [MarshalAs(UnmanagedType.LPStr)] string entryPoint,
        [MarshalAs(UnmanagedType.LPStr)] string target,
        uint flags1, uint flags2,
        out ID3DBlob? code, out ID3DBlob? errors);

    public static byte[] Compile(byte[] source, string name, string target)
    {
        var result = D3DCompile(source, (nuint)source.Length, name, IntPtr.Zero, IntPtr.Zero,
            "main", target, OptimizationLevel3, 0, out var code, out var errors);
        if (result >= 0 && code != null) return Read(code);

        var message = errors is null ? "no details" : Encoding.ASCII.GetString(Read(errors));
        throw new InvalidOperationException($"{name} did not compile (0x{result:X8}): {message}");
    }

    private static byte[] Read(ID3DBlob blob)
    {
        var bytes = new byte[(int)blob.GetBufferSize()];
        Marshal.Copy(blob.GetBufferPointer(), bytes, 0, bytes.Length);
        Marshal.ReleaseComObject(blob);
        return bytes;
    }
}
