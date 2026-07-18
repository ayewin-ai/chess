Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
if (-not ([System.Management.Automation.PSTypeName]'Win32Test').Type) {
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Win32Test {
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] public static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@
}

function Activate-Window {
    $hwnd = Get-Hwnd
    [Win32Test]::ShowWindow($hwnd, 9) | Out-Null  # SW_RESTORE
    # ALT 鍵敲一下可以繞過 Windows 的 foreground-lock 限制，讓背景程序也能成功搶到前景焦點
    [Win32Test]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero) | Out-Null
    [Win32Test]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero) | Out-Null
    [Win32Test]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 200
}

function Get-Hwnd { (Get-Process -Name "XiangqiWinUI").MainWindowHandle }

function Save-Screenshot($path) {
    $hwnd = Get-Hwnd
    $rect = New-Object Win32Test+RECT
    [Win32Test]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $bmp = New-Object System.Drawing.Bitmap $width, $height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $hdc = $g.GetHdc()
    [Win32Test]::PrintWindow($hwnd, $hdc, 2) | Out-Null
    $g.ReleaseHdc($hdc)
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}

function Click-ButtonByName($name) {
    $root = [System.Windows.Automation.AutomationElement]::FromHandle((Get-Hwnd))
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $el = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($null -eq $el) { Write-Host "NOT FOUND: $name"; return $false }
    $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    return $true
}

function Get-ToggleState($name) {
    $root = [System.Windows.Automation.AutomationElement]::FromHandle((Get-Hwnd))
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $el = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($null -eq $el) { return $null }
    $toggle = $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    return $toggle.Current.ToggleState
}

function ClickScreenPoint($x, $y) {
    [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point([int]$x, [int]$y)
    Start-Sleep -Milliseconds 100
    [Win32Test]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero) # LEFTDOWN
    Start-Sleep -Milliseconds 50
    [Win32Test]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero) # LEFTUP
}

function Get-BoardOffset {
    $root = [System.Windows.Automation.AutomationElement]::FromHandle((Get-Hwnd))
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, "楚 河")
    $el = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($null -eq $el) { Write-Host "river text not found"; return $null }
    $r = $el.Current.BoundingRectangle
    $screenCenterX = $r.X + $r.Width/2
    $screenCenterY = $r.Y + $r.Height/2
    return @{ OffsetX = $screenCenterX - 164; OffsetY = $screenCenterY - 314 }
}

function ClickCell($r, $c) {
    $off = Get-BoardOffset
    $x = $off.OffsetX + 44 + $c*60
    $y = $off.OffsetY + 44 + $r*60
    ClickScreenPoint $x $y
}
