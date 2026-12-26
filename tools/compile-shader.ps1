# Compiles assets\Glass.hlsl with the Direct3D compiler that ships in Windows. Only needed after editing the shader.
Add-Type -Namespace V -Name Hlsl -MemberDefinition @'
[DllImport("d3dcompiler_47.dll")] public static extern int D3DCompile(byte[] src, IntPtr len, string name, IntPtr defs, IntPtr inc, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr errors);
[UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate IntPtr Get(IntPtr self);
public static byte[] Read(IntPtr blob) {
    IntPtr vt = Marshal.ReadIntPtr(blob);
    var ptr = (Get)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, 3 * IntPtr.Size), typeof(Get));
    var len = (Get)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, 4 * IntPtr.Size), typeof(Get));
    var b = new byte[(int)len(blob)]; Marshal.Copy(ptr(blob), b, 0, b.Length); return b;
}
'@
$assets = Join-Path (Split-Path $PSScriptRoot) 'assets'
$src = [IO.File]::ReadAllBytes("$assets\Glass.hlsl")
$code = [IntPtr]::Zero; $err = [IntPtr]::Zero
$hr = [V.Hlsl]::D3DCompile($src, [IntPtr]$src.Length, 'Glass.hlsl', [IntPtr]::Zero, [IntPtr]::Zero, 'main', 'ps_3_0', 0, 0, [ref]$code, [ref]$err)
if ($err -ne [IntPtr]::Zero) { [Text.Encoding]::ASCII.GetString([V.Hlsl]::Read($err)) }
if ($hr -ne 0) { throw 'Shader did not compile.' }
[IO.File]::WriteAllBytes("$assets\Glass.ps", [V.Hlsl]::Read($code))
"Glass.ps: $((Get-Item "$assets\Glass.ps").Length) bytes"
