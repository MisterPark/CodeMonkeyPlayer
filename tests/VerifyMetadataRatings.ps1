$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$root=Split-Path -Parent $PSScriptRoot
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $root 'CodeMonkeyPlayer/bin/Release/CodeMonkeyPlayer.exe'))
$temporary=Join-Path $root ('CodeMonkeyPlayer/obj/ratings-test-'+[Guid]::NewGuid().ToString('N'))
$store=[CodeMonkeyPlayer.MetadataStore]::new($temporary)
$file=Join-Path $temporary 'video.mp4'
function Assert($value,$message) { if (!$value) { throw $message } }
[IO.Directory]::CreateDirectory($temporary) | Out-Null
[IO.File]::WriteAllText($store.MetadataPath($file),'{"Name":"legacy","FilePath":"","WatchHistoryUtc":[],"Comment":"keep"}')
$data=$store.Read($file)
Assert ($null -eq $data.FaceScore -and $null -eq $data.BodyScore -and ![string]::IsNullOrWhiteSpace($data.Country)) 'Legacy defaults missing'
$data.FaceScore=8.5; $data.BodyScore=0; $data.Country='Japan'; $store.Save($data)
$data=$store.RecordWatch($file,[DateTime]::UtcNow)
$loaded=$store.Read($file)
Assert ($loaded.FaceScore -eq 8.5 -and $loaded.BodyScore -eq 0 -and $loaded.Country -eq 'Japan' -and $loaded.Comment -eq 'keep') 'Playback overwrote user ratings'
$automatic=$loaded.ScoreAt([DateTime]::UtcNow)
$loaded.FaceScore=99; $loaded.BodyScore=-1
Assert ($loaded.FaceScore -eq 10 -and $loaded.BodyScore -eq 0) 'Rating bounds failed'
Assert ([Math]::Abs($loaded.ScoreAt([DateTime]::UtcNow)-$automatic-3) -lt 0.1) 'Face rating weight is not 2'
$scoreExample=[CodeMonkeyPlayer.VideoMetadata]::new()
$scoreTime=[DateTime]::UtcNow
Assert ($scoreExample.ScoreAt($scoreTime) -eq 0) 'Missing ratings/history should score zero'
$scoreExample.FaceScore=8; $scoreExample.BodyScore=7
Assert ($scoreExample.ScoreAt($scoreTime) -eq 30) 'Unwatched video must include personal ratings'
$scoreExample.WatchHistoryUtc.Add($scoreTime)
Assert ($scoreExample.ScoreAt($scoreTime) -eq 75) 'Combined viewing and personal score incorrect'
$scoreExample.FaceScore=$null
Assert ($scoreExample.ScoreAt($scoreTime) -eq 59) 'Unset face score must remove its contribution'
$scoreExample.BodyScore=$null
Assert ($scoreExample.ScoreAt($scoreTime) -eq 45) 'Legacy unrated score changed'
$panel=[Activator]::CreateInstance($assembly.GetType('CodeMonkeyPlayer.LibraryPanel'),[object[]]@($store,[Action[string]]{param($path)}))
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
function Field($name) { $panel.GetType().GetField($name,$flags).GetValue($panel) }
try {
    $panel.ShowVideo($file)
    Assert ((Field 'faceRated').Checked -and (Field 'faceScore').Value -eq 8.5 -and (Field 'country').Text -eq 'Japan') 'Editor did not load ratings'
    (Field 'faceRated').Checked=$false
    (Field 'bodyRated').Checked=$true
    (Field 'bodyScore').Value=9.1
    (Field 'country').Text=''
    Assert ($panel.SaveEdits()) 'Editor save failed'
    $loaded=$store.Read($file)
    Assert ($null -eq $loaded.FaceScore -and $loaded.BodyScore -eq 9.1 -and ![string]::IsNullOrWhiteSpace($loaded.Country)) 'Unset/custom rating or unknown country failed'
    Assert ($loaded.PlayCount -eq 1 -and $loaded.Comment -eq 'keep') 'Editor lost watch history/comment'
    Assert ((Field 'stats').Text.Contains($loaded.Score.ToString('0.00'))) 'Editor score did not refresh after save'
} finally { $panel.Dispose() }
Write-Output 'PASS: legacy defaults, nullable/zero/decimal ratings, bounds, country, playback preservation, weighted combined score, score refresh after save.'
