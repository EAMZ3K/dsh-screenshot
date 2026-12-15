# Programmatic self-test for the annotation stage of DshShot.Selector.
# Drives the real message pipeline (SendMessage with WM_LBUTTON*) so the test
# exercises the same code a mouse does, then clicks the toolbar buttons and
# inspects the composited result: shapes in red, a freehand stroke, a red text
# label and a blue text label, minus one stroke removed by Undo.
#
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File selftest-annotations.ps1 [-OutFile path.png]
param([string]$OutFile = (Join-Path $env:TEMP 'dsh-screenshot-selftest.png'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$references = @(
  [System.Drawing.Bitmap].Assembly.Location
  [System.Windows.Forms.Form].Assembly.Location
)
Add-Type -Path (Join-Path $PSScriptRoot 'DshShot.cs') -ReferencedAssemblies $references
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class DshShotTestInput {
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
  public static void Down(IntPtr h, int x, int y) { SendMessage(h, 0x0201, new IntPtr(1), Pack(x, y)); }
  public static void Move(IntPtr h, int x, int y) { SendMessage(h, 0x0200, new IntPtr(1), Pack(x, y)); }
  public static void Up(IntPtr h, int x, int y) { SendMessage(h, 0x0202, IntPtr.Zero, Pack(x, y)); }
  public static void Key(IntPtr h, int vk) {
    SendMessage(h, 0x0100, new IntPtr(vk), new IntPtr(0x001C0001));
    SendMessage(h, 0x0101, new IntPtr(vk), new IntPtr(unchecked((int)0xC01C0001)));
  }
  static IntPtr Pack(int x, int y) { return new IntPtr((y << 16) | (x & 0xFFFF)); }
}
'@

$vs = [System.Windows.Forms.SystemInformation]::VirtualScreen
$frozen = New-Object System.Drawing.Bitmap $vs.Width, $vs.Height
$g = [System.Drawing.Graphics]::FromImage($frozen)
$g.Clear([System.Drawing.Color]::FromArgb(40, 60, 80))
$g.Dispose()

$form = New-Object 'DshShot+Selector'($frozen, $vs, 40)
$flags = [System.Reflection.BindingFlags]'Instance,NonPublic,Public'
$type = $form.GetType()
function Field([string]$name) { return $type.GetField($name, $flags).GetValue($form) }

function Note([string]$text) { [Console]::WriteLine($text) }
function Assert([bool]$condition, [string]$message) { if (-not $condition) { throw "ASSERT: $message" } }
function FindControl([string]$name) {
  $control = $form.Controls | Where-Object { $_.Name -eq $name } | Select-Object -First 1
  if (-not $control) { throw "control not found: $name" }
  return $control
}
function ClickTool([string]$name) { (FindControl $name).PerformClick(); Start-Sleep -Milliseconds 60 }
function Draw([int]$x1, [int]$y1, [int]$x2, [int]$y2) {
  $handle = $form.Handle
  [DshShotTestInput]::Down($handle, $x1, $y1)
  [DshShotTestInput]::Move($handle, [int](($x1 + $x2) / 2), [int](($y1 + $y2) / 2))
  [DshShotTestInput]::Move($handle, $x2, $y2)
  [DshShotTestInput]::Up($handle, $x2, $y2)
  Start-Sleep -Milliseconds 60
}
function TypeText([string]$text, [bool]$pressEnter) {
  $box = FindControl 'text-input'
  $box.Text = $text
  Start-Sleep -Milliseconds 80
  if ($pressEnter) { [DshShotTestInput]::Key($box.Handle, 13); Start-Sleep -Milliseconds 120 }
}

$script:step = 0
$script:failed = $false
$script:blue = [System.Drawing.Color]::FromArgb(47, 111, 235)
$script:red = [System.Drawing.Color]::FromArgb(232, 62, 62)
$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 350
$timer.Add_Tick({
  $script:step++
  try {
    switch ($script:step) {
      1 {
        $handle = $form.Handle
        [DshShotTestInput]::Down($handle, 100, 100)
        [DshShotTestInput]::Move($handle, 250, 200)
        [DshShotTestInput]::Move($handle, 400, 300)
        [DshShotTestInput]::Up($handle, 400, 300)
        $editing = Field 'editing'
        $visible = ($form.Controls | Where-Object { $_.Visible -and $_.Name -ne 'text-input' }).Count
        Note ("step1 selection=" + $form.Selection + " editing=" + $editing + " visibleBarControls=" + $visible)
        Assert $editing 'selection should enter editing'
        Assert ($visible -eq 13) "expected 13 visible bar controls, got $visible"
        Assert ($form.Selection.Width -eq 300 -and $form.Selection.Height -eq 200) 'selection should be 300x200'
        $rect = FindControl 'tool-rect'
        Assert ($rect.BackColor -eq [System.Drawing.Color]::FromArgb(232, 240, 255)) 'rect tool should be highlighted by default'
      }
      2 {
        # Rectangle with the default red colour.
        Draw 150 150 350 250
        $list = Field 'annotations'
        Assert ($list.Count -eq 1) "rect: expected 1 annotation, got $($list.Count)"
        Assert ($list[0].Kind -eq 0) 'first annotation should be a rectangle'
        Note ("step2 rect annotations=" + $list.Count)
      }
      3 {
        ClickTool 'tool-ellipse'
        Draw 160 160 340 240
        $list = Field 'annotations'
        Assert ($list.Count -eq 2 -and $list[1].Kind -eq 1) 'ellipse annotation missing'
        Note ("step3 ellipse annotations=" + $list.Count)
      }
      4 {
        ClickTool 'tool-arrow'
        Draw 200 260 380 160
        $list = Field 'annotations'
        Assert ($list.Count -eq 3 -and $list[2].Kind -eq 2) 'arrow annotation missing'
        Note ("step4 arrow annotations=" + $list.Count)
      }
      5 {
        ClickTool 'tool-pen'
        $h = $form.Handle
        [DshShotTestInput]::Down($h, 140, 270)
        [DshShotTestInput]::Move($h, 150, 280)
        [DshShotTestInput]::Move($h, 160, 270)
        [DshShotTestInput]::Move($h, 180, 285)
        [DshShotTestInput]::Move($h, 210, 275)
        [DshShotTestInput]::Up($h, 210, 275)
        $list = Field 'annotations'
        Assert ($list.Count -eq 4 -and $list[3].Kind -eq 3) 'pen annotation missing'
        Assert ($list[3].Points.Count -ge 3) 'pen should collect several points'
        Note ("step5 pen points=" + $list[3].Points.Count)
      }
      6 {
        ClickTool 'tool-text'
        $h = $form.Handle
        [DshShotTestInput]::Down($h, 220, 170)
        [DshShotTestInput]::Up($h, 220, 170)
        Assert ($null -ne (Field 'activeText')) 'text tool should open an inline text box'
        TypeText ([string]([char]0x9CB8) + [char]0x9C7C + ' Hello') $true
        $list = Field 'annotations'
        Assert ($list.Count -eq 5 -and $list[4].Kind -eq 4) 'text annotation was not committed on Enter'
        Assert ($null -eq (Field 'activeText')) 'text box should close after Enter'
        Note ("step6 text='" + $list[4].Text + "' annotations=" + $list.Count)
      }
      7 {
        # Blue text: pick the blue swatch, type, then click elsewhere to commit.
        (FindControl 'color-blue').PerformClick()
        $h = $form.Handle
        [DshShotTestInput]::Down($h, 130, 215)
        [DshShotTestInput]::Up($h, 130, 215)
        TypeText ([string]([char]0x84DD) + [char]0x8272) $false
        $box = FindControl 'text-input'
        Assert ($box.ForeColor -eq $script:blue) 'blue text box should use blue ink'
        Assert ($box.BackColor -eq [System.Drawing.Color]::White) 'blue text box should keep a white editing background'
        # A click inside the selection settles the text without drawing anything new.
        [DshShotTestInput]::Down($h, 300, 120)
        [DshShotTestInput]::Up($h, 300, 120)
        $list = Field 'annotations'
        Assert ($list.Count -eq 6) "click-commit: expected 6 annotations, got $($list.Count)"
        Assert ($list[5].Kind -eq 4 -and $list[5].Color -eq $script:blue) 'second text should be blue'
        Note ("step7 blueText='" + $list[5].Text + "' color=" + $list[5].Color.Name)
      }
      8 {
        # White ink uses a dark editing background so the glyphs stay readable.
        (FindControl 'color-white').PerformClick()
        ClickTool 'tool-text'
        $h = $form.Handle
        [DshShotTestInput]::Down($h, 130, 112)
        [DshShotTestInput]::Up($h, 130, 112)
        $box = FindControl 'text-input'
        Assert ($box.BackColor -ne [System.Drawing.Color]::White) 'white ink should edit on a dark background'
        TypeText 'White 123' $true
        $list = Field 'annotations'
        Assert ($list.Count -eq 7 -and $list[6].Color -eq [System.Drawing.Color]::White) 'white text missing'
        (FindControl 'color-amber').PerformClick()
        ClickTool 'tool-pen'
        Draw 140 285 300 285
        $list = Field 'annotations'
        Assert ($list.Count -eq 8 -and $list[7].Color -eq [System.Drawing.Color]::FromArgb(245, 166, 35)) 'amber stroke missing'
        Note ("step8 annotations=" + $list.Count)
      }
      9 {
        (FindControl 'action-undo').PerformClick()
        $list = Field 'annotations'
        Assert ($list.Count -eq 7) "undo: expected 7 annotations, got $($list.Count)"
        Assert (-not ($list | Where-Object { $_.Color -eq [System.Drawing.Color]::FromArgb(245, 166, 35) })) 'undo should have removed the amber stroke'
        Note ("step9 after undo annotations=" + $list.Count)
        # Draw the amber stroke again so the final pixels prove the swatch colour works.
        ClickTool 'tool-pen'
        Draw 140 285 300 285
        $list = Field 'annotations'
        Assert ($list.Count -eq 8 -and $list[7].Color -eq [System.Drawing.Color]::FromArgb(245, 166, 35)) 'amber stroke missing after undo test'
        (FindControl 'action-confirm').PerformClick()
      }
    }
  } catch {
    Note ("TICK ERROR step " + $script:step + ": " + $_.Exception.Message)
    $script:failed = $true
    $timer.Stop()
    $form.Close()
  }
})
$timer.Start()
try { [System.Windows.Forms.Application]::Run($form) } finally { $timer.Stop(); $timer.Dispose() }

if ($script:failed) { throw 'self-test aborted before the toolbar was used' }
if ($null -eq $form.Result) { throw 'no result bitmap' }
Note ("result " + $form.Result.Width + 'x' + $form.Result.Height + " cancelled=" + $form.Cancelled)

$redCount = 0
$blueCount = 0
$whiteCount = 0
$amberCount = 0
for ($x = 0; $x -lt $form.Result.Width; $x += 1) {
  for ($y = 0; $y -lt $form.Result.Height; $y += 1) {
    $p = $form.Result.GetPixel($x, $y)
    if ($p.R -eq 232 -and $p.G -eq 62 -and $p.B -eq 62) { $redCount++ }
    if ($p.R -eq 47 -and $p.G -eq 111 -and $p.B -eq 235) { $blueCount++ }
    if ($p.R -gt 235 -and $p.G -gt 235 -and $p.B -gt 235) { $whiteCount++ }
    if ($p.R -eq 245 -and $p.G -eq 166 -and $p.B -eq 35) { $amberCount++ }
  }
}
Note ("exact ink pixels: red=$redCount blue=$blueCount white=$whiteCount amber=$amberCount")
$form.Result.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png)
Note ("saved " + $OutFile)
$form.Result.Dispose()
$frozen.Dispose()

$failures = @()
if ($redCount -lt 300) { $failures += 'not enough red annotation pixels' }
if ($blueCount -lt 40) { $failures += 'no blue text pixels' }
if ($amberCount -lt 20) { $failures += 'no amber stroke pixels' }
if ($whiteCount -lt 20) { $failures += 'no white text pixels' }
if ($failures.Count -gt 0) { Note ('SELFTEST FAIL: ' + ($failures -join '; ')); throw 'self-test failed' }
Note 'SELFTEST OK'
