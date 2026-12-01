param([Parameter(Mandatory=$true)][string]$Binary,[switch]$VerifyWired)
$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Binary)))
$native = $assembly.GetType('KeyLuma.NativeLighting')
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$utf16Reader = Add-Type -PassThru -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class ProductProbe {
    [DllImport("hid.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.U1)]
    public static extern bool HidD_GetProductString(SafeFileHandle h, StringBuilder output, int bytes);
}
'@
$paths = $native.GetMethod('HidPaths',$flags).Invoke($null,@())
foreach ($path in $paths) {
    if ($path -notlike '*vid_0c45&pid_800a*') { continue }
    $handle = $native.GetMethod('Open',$flags).Invoke($null,@($path,[uint32]0))
    try {
        if ($handle.IsInvalid) { Write-Output "unavailable $path"; continue }
        $product = $native.GetMethod('ReadProduct',$flags).Invoke($null,@($handle))
        $buffer = New-Object Text.StringBuilder 128
        $readOK = $utf16Reader::HidD_GetProductString($handle,$buffer,256)
        $params = @($handle,$null)
        $capsOK = $native.GetMethod('ReadCaps',$flags).Invoke($null,$params)
        $caps = $params[1]
        '{0} | KeyLuma="{1}" | Windows="{2}" | Usage={3:X4}:{4:X4} | In={5} Out={6} Feature={7}' -f (($path -split '#')[1]),$product,$buffer.ToString(),$caps.UsagePage,$caps.Usage,$caps.InputReportBytes,$caps.OutputReportBytes,$caps.FeatureReportBytes
    } finally { $handle.Dispose() }
}
$svc = $assembly.GetType('KeyLuma.KeyboardService')
$status = $svc.GetMethod('Detect',$flags).Invoke($null,@('s75pro'))
'State ' + (($status.GetType().GetFields('Instance,NonPublic') | ForEach-Object { $_.Name + '=' + $_.GetValue($status) }) -join ' ')
if ($VerifyWired) {
    if ($status.GetType().GetField('Backend','Instance,NonPublic').GetValue($status) -ne 'hid') { throw 'Wired detection failed' }
    $config = $native.GetMethod('FindS75',$flags).Invoke($null,@($false))
    $screenArgs = @([int]0)
    $screen = $native.GetMethod('FindS75Screen',$flags).Invoke($null,$screenArgs)
    if (!$config -or !$screen -or $config -eq $screen) { throw 'Missing control or TFT interface' }
    $open = $native.GetMethod('CreateFile',$flags)
    foreach ($endpoint in @($config,$screen)) {
        $isControl = $endpoint -eq $config
        $port = $open.Invoke($null,@($endpoint,[uint32]3221225472,[uint32]0,[IntPtr]::Zero,[uint32]3,[uint32]$(if ($isControl) { 0 } else { 1073741824 }),[IntPtr]::Zero))
        try {
            if ($port.IsInvalid) { throw ('Could not open ' + $endpoint) }
            if ($isControl) {
                $reply = [byte[]]::new(65)
                if (!$native.GetMethod('HidD_GetFeature',$flags).Invoke($null,@($port,$reply,$reply.Length))) { throw 'HID feature read failed' }
                'USB control opened; GET_FEATURE succeeded.'
            } else { 'TFT interface opened.' }
        } finally { $port.Dispose() }
    }
}
