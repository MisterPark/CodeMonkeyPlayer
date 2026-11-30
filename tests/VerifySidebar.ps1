param([string]$Configuration='Release')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$root=Split-Path -Parent $PSScriptRoot
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $root "CodeMonkeyPlayer/bin/$Configuration/CodeMonkeyPlayer.exe"))
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$type=$assembly.GetType('CodeMonkeyPlayer.Form1')
$temporary=Join-Path $root ('CodeMonkeyPlayer/obj/sidebar-test-'+[Guid]::NewGuid().ToString('N'))
$ctor=$type.GetConstructor($flags,$null,[type[]]@([string],[string]),$null)
$form=$ctor.Invoke([object[]]@([string](Join-Path $temporary 'settings.ini'),[string](Join-Path $temporary 'legacy.ini')))
function Field($name) { $type.GetField($name,$flags).GetValue($form) }
function Invoke($name) { $type.GetMethod($name,$flags).Invoke($form,@()) | Out-Null }
function Assert($condition,$message) { if (!$condition) { throw $message } }
try {
    $form.StartPosition='Manual'; $form.Location=[Drawing.Point]::new(-30000,-30000); $form.ShowInTaskbar=$false
    $form.Show(); [Windows.Forms.Application]::DoEvents()
    $panel=Field 'library'; $tabs=$panel.Tabs
    Assert ($tabs.TabPages.Count -eq 3) 'Expected three sidebar tabs'
    Assert ((Field 'playlist').Parent -eq $panel.PlaylistPage) 'Playlist not hosted in tab'
    Assert ($panel.FindForm() -eq $form) 'Library is a popup'
    $toggle=Field 'sidebarToggle'; $sidebar=Field 'sidebar'
    Assert ($sidebar.Visible -and $toggle.Visible) 'Sidebar and toggle should initially be visible'
    $toggle.PerformClick(); Assert (!$sidebar.Visible -and $toggle.Visible) 'Collapse hid the restore button'
    Invoke 'ToggleFullscreen'; Invoke 'ToggleFullscreen'
    Assert (!$sidebar.Visible -and $toggle.Visible) 'Fullscreen reset collapsed state'
    $type.GetMethod('HandleShortcut',$flags).Invoke($form,@([Windows.Forms.Keys]::F9)) | Out-Null
    Assert $sidebar.Visible 'F9 did not reopen sidebar'
    $tabs.SelectedTab=$panel.MetadataPage
    $comment=$panel.GetType().GetField('comment',$flags).GetValue($panel)
    $comment.Focus() | Out-Null
    $before=(Field 'mute').Checked
    $args=[object[]]@([Windows.Forms.Message]::new(),[Windows.Forms.Keys]::M)
    $type.GetMethod('ProcessCmdKey',$flags).Invoke($form,$args) | Out-Null
    Assert ((Field 'mute').Checked -eq $before) 'Typing M toggled playback mute'
    $tabs.SelectedTab=$panel.WorkPage
    $form.ClientSize=[Drawing.Size]::new(900,500); [Windows.Forms.Application]::DoEvents()
    $video=Field 'video'
    Assert ($video.Width -gt 350 -and $sidebar.Width -ge 360) 'Minimum-size video/sidebar layout unusable'
    $form.ClientSize=[Drawing.Size]::new(1100,680); [Windows.Forms.Application]::DoEvents()
    $bitmap=[Drawing.Bitmap]::new($form.Width,$form.Height)
    try { $form.DrawToBitmap($bitmap,[Drawing.Rectangle]::new(0,0,$form.Width,$form.Height)); $bitmap.Save((Join-Path $PSScriptRoot 'sidebar-preview.png')) } finally { $bitmap.Dispose() }
    Write-Output 'PASS: embedded three-tab sidebar, button/F9 toggle, fullscreen restores collapsed state, text shortcut isolation, minimum-size layout.'
} finally { $form.Close(); $form.Dispose() }
