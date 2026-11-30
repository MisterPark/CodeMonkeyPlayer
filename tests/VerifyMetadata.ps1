$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$root=Split-Path -Parent $PSScriptRoot
[Reflection.Assembly]::LoadFrom((Join-Path $root 'CodeMonkeyPlayer/bin/Release/CodeMonkeyPlayer.exe')) | Out-Null
$temporary=Join-Path $root ('CodeMonkeyPlayer/obj/metadata-test-'+[Guid]::NewGuid().ToString('N'))
$store=[CodeMonkeyPlayer.MetadataStore]::new($temporary)
$first=Join-Path $temporary 'one/video.mp4'
$second=Join-Path $temporary 'two/video.mp4'
function Assert($value,$message) { if (!$value) { throw $message } }
$data=$store.Read($first)
Assert ($data.Name -eq 'video.mp4' -and $data.PlayCount -eq 0 -and $data.Score -eq 0) 'Incorrect initial metadata'
Assert (!(Test-Path $store.MetadataPath($first))) 'Browsing must not create metadata'
$now=[DateTime]::UtcNow
$data=$store.RecordWatch($first,$now.AddDays(-8))
$oldScore=$data.ScoreAt($now)
$data.Name='사용자 제목'
$data.Comment="코멘트`n두 번째 줄"
$store.Save($data)
$data=$store.RecordWatch($first,$now)
$loaded=$store.Read($first)
Assert ($loaded.Name -eq '사용자 제목' -and $loaded.Comment.Contains('두 번째')) 'Viewing overwrote user edits'
Assert ($loaded.PlayCount -eq 2 -and $loaded.WatchHistoryUtc.Count -eq 2) 'History did not persist'
Assert ($loaded.ScoreAt($now) -gt $oldScore -and $loaded.ScoreAt($now.AddDays(10)) -lt $loaded.ScoreAt($now)) 'Recency scoring does not decay'
Assert ($store.MetadataPath($first) -ne $store.MetadataPath($second)) 'Same filename in different folders collides'
$store.SaveFolders([string[]]@($temporary))
Assert ($store.ReadFolders()[0] -eq $temporary) 'Work folders did not persist'
[IO.File]::WriteAllText($store.MetadataPath($second),'{ broken')
$rejected=$false
try { $store.RecordWatch($second,$now) | Out-Null } catch { $rejected=$true }
Assert $rejected 'Malformed metadata was silently overwritten'
Assert ([IO.File]::ReadAllText($store.MetadataPath($second)) -eq '{ broken') 'Malformed metadata was destroyed'
$assembly=[CodeMonkeyPlayer.MetadataStore].Assembly
$formType=$assembly.GetType('CodeMonkeyPlayer.LibraryPanel')
$callback=[Action[string]] { param($file) }
$panel=[Activator]::CreateInstance($formType,[object[]]@($store,$callback))
$form=[Windows.Forms.Form]::new(); $form.ClientSize=[Drawing.Size]::new(410,740); $form.Controls.Add($panel); $panel.Tabs.SelectedTab=$panel.MetadataPage
try {
    $form.StartPosition='Manual'; $form.Location=[Drawing.Point]::new(-30000,-30000); $form.ShowInTaskbar=$false
    $form.Show(); $panel.ShowVideo($first); [Windows.Forms.Application]::DoEvents()
    $bitmap=[Drawing.Bitmap]::new($form.Width,$form.Height)
    try { $form.DrawToBitmap($bitmap,[Drawing.Rectangle]::new(0,0,$form.Width,$form.Height)); $bitmap.Save((Join-Path $PSScriptRoot 'metadata-preview.png')) } finally { $bitmap.Dispose() }
} finally { $form.Dispose() }
Write-Output 'PASS: metadata defaults, creation on viewing, edits preserved, history/score decay, path identity, folders, corrupt-file preservation, library layout.'

# Exercise the playback integration without opening a decoder or a user video.
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$player=[CodeMonkeyPlayer.Form1]::new()
try {
    $player.GetType().GetField('metadataStore',$flags).SetValue($player,$store)
    $video=$player.GetType().GetField('video',$flags).GetValue($player)
    $video.GetType().GetProperty('MediaPath').SetValue($video,$first)
    $stateProperty=$video.GetType().GetProperty('State')
    $stateProperty.SetValue($video,[Enum]::Parse($stateProperty.PropertyType,'Playing'))
    $record=$player.GetType().GetMethod('RecordViewing',$flags)
    $record.Invoke($player,@()) | Out-Null
    Assert ($store.Read($first).PlayCount -eq 2) 'Zero-position/opening counted as watching'
    $video.GetType().GetProperty('Position').SetValue($video,1.0)
    $record.Invoke($player,@()) | Out-Null
    $record.Invoke($player,@()) | Out-Null
    Assert ($store.Read($first).PlayCount -eq 3) 'One playback session counted more than once'
    $stateProperty.SetValue($video,[Enum]::Parse($stateProperty.PropertyType,'Paused'))
    $record.Invoke($player,@()) | Out-Null
    $stateProperty.SetValue($video,[Enum]::Parse($stateProperty.PropertyType,'Playing'))
    $record.Invoke($player,@()) | Out-Null
    Assert ($store.Read($first).PlayCount -eq 3) 'Pause/resume counted twice'
    $player.GetType().GetField('watchRecorded',$flags).SetValue($player,$false)
    $record.Invoke($player,@()) | Out-Null
    Assert ($store.Read($first).PlayCount -eq 4) 'New playback not counted'
} finally { $player.Dispose() }
Write-Output 'PASS: playback integration excludes opening and pause/resume duplicates; new playback increments count.'
