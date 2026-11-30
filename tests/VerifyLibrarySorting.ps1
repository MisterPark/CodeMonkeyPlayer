$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$root=Split-Path -Parent $PSScriptRoot
$assembly=[Reflection.Assembly]::LoadFrom((Join-Path $root 'CodeMonkeyPlayer/bin/Release/CodeMonkeyPlayer.exe'))
$temporary=Join-Path $root ('CodeMonkeyPlayer/obj/library-sort-test-'+[Guid]::NewGuid().ToString('N'))
$videos=Join-Path $temporary 'videos'
[IO.Directory]::CreateDirectory($videos) | Out-Null
$store=[CodeMonkeyPlayer.MetadataStore]::new((Join-Path $temporary 'metadata'))
function Assert($value,$message) { if (!$value) { throw $message } }
$now=[DateTime]::UtcNow
$rows=[Collections.Generic.List[CodeMonkeyPlayer.VideoMetadata]]::new()
foreach($index in 1..3) {
    $file=Join-Path $videos "video-$index.mp4"
    [IO.File]::WriteAllBytes($file,[byte[]]@())
    $item=$store.Read($file); $item.Name="Title $index"
    $item.Country=@('Japan','Korea','France')[$index-1]
    $item.Comment="Comment $index"
    $rows.Add($item)
}
$rows[0].FaceScore=2; $rows[1].FaceScore=10
$rows[0].BodyScore=8; $rows[1].BodyScore=2
1..2 | ForEach-Object { $rows[0].WatchHistoryUtc.Add($now.AddDays(-20)) }
1..10 | ForEach-Object { $rows[1].WatchHistoryUtc.Add($now.AddDays(-1)) }
$rows[0].Performers=[CodeMonkeyPlayer.VideoMetadata]::ParsePerformers(" Alice , Bob`nALICE;  Bob ;")
$rows[1].Performers=[CodeMonkeyPlayer.VideoMetadata]::ParsePerformers('Bob, Carol')
Assert ($rows[0].Performers.Count -eq 2 -and $rows[0].Performers[0] -eq 'Alice') 'Performer normalization failed'
foreach($item in $rows) { $store.Save($item) }
$store.SaveFolders([string[]]@($videos))
$restored=$store.Read($rows[0].FilePath)
Assert ($restored.Performers.Count -eq 2) 'Performers not persisted'
$restored=$store.RecordWatch($rows[0].FilePath,$now)
Assert ($restored.Performers.Count -eq 2) 'Playback erased performers'
$firstAscending=@{ FileName=0; Score=2; PlayCount=2; Name=0; LastWatched=0; FaceScore=0; BodyScore=1; Country=2; Performers=0; FilePath=0; Comment=0 }
$firstDescending=@{ FileName=2; Score=1; PlayCount=1; Name=2; LastWatched=1; FaceScore=1; BodyScore=0; Country=1; Performers=1; FilePath=2; Comment=2 }
foreach($field in [Enum]::GetValues([CodeMonkeyPlayer.LibrarySort])) {
    foreach($descending in @($false,$true)) {
        $sorted=[CodeMonkeyPlayer.LibraryQuery]::Select($rows,$field,$descending,$now,$null,$false)
        Assert ($sorted.Count -eq 3) "Sort lost rows: $field"
        $expected=if($descending) { $firstDescending[$field.ToString()] } else { $firstAscending[$field.ToString()] }
        Assert ($sorted[0].FilePath -eq $rows[$expected].FilePath) "Wrong order: $field, descending=$descending"
    }
}
$sorted=[CodeMonkeyPlayer.LibraryQuery]::Select($rows,[CodeMonkeyPlayer.LibrarySort]::PlayCount,$true,$now,$null,$false)
Assert ($sorted[0].PlayCount -eq 10 -and $sorted[1].PlayCount -eq 2) 'Counts sorted as strings'
$sorted=[CodeMonkeyPlayer.LibraryQuery]::Select($rows,[CodeMonkeyPlayer.LibrarySort]::FaceScore,$true,$now,$null,$false)
Assert ($sorted[0].FaceScore -eq 10 -and $null -eq $sorted[2].FaceScore) 'Descending rating order/missing placement failed'
$sorted=[CodeMonkeyPlayer.LibraryQuery]::Select($rows,[CodeMonkeyPlayer.LibrarySort]::FaceScore,$false,$now,$null,$false)
Assert ($sorted[0].FaceScore -eq 2 -and $null -eq $sorted[2].FaceScore) 'Ascending rating order/missing placement failed'
$sorted=[CodeMonkeyPlayer.LibraryQuery]::Select($rows,[CodeMonkeyPlayer.LibrarySort]::Score,$true,$now,'bob',$false)
Assert ($sorted.Count -eq 2 -and $sorted[0].FilePath -eq $rows[1].FilePath) 'Multi-performer filtering or score order failed'
Assert ([CodeMonkeyPlayer.LibraryQuery]::Select($rows,[CodeMonkeyPlayer.LibrarySort]::FileName,$false,$now,$null,$true).Count -eq 1) 'Unassigned filter failed'
Assert ([CodeMonkeyPlayer.LibraryQuery]::Select($rows,[CodeMonkeyPlayer.LibrarySort]::FileName,$false,$now,'Nobody',$false).Count -eq 0) 'No-match filter failed'

# Existing JSON without the new field retains an empty performer list.
[IO.File]::WriteAllText($store.MetadataPath((Join-Path $temporary 'legacy.mp4')),'{"Name":"legacy","WatchHistoryUtc":[]}')
Assert ($store.Read((Join-Path $temporary 'legacy.mp4')).Performers.Count -eq 0) 'Legacy performer default failed'
$panel=[Activator]::CreateInstance($assembly.GetType('CodeMonkeyPlayer.LibraryPanel'),[object[]]@($store,[Action[string]]{param($path)}))
$hostForm=[Windows.Forms.Form]::new(); $hostForm.ClientSize=[Drawing.Size]::new(410,740); $hostForm.Controls.Add($panel)
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
function Field($name) { $panel.GetType().GetField($name,$flags).GetValue($panel) }
try {
    $hostForm.StartPosition='Manual'; $hostForm.Location=[Drawing.Point]::new(-30000,-30000); $hostForm.ShowInTaskbar=$false; $hostForm.Show()
    $panel.Tabs.SelectedTab=$panel.WorkPage
    $deadline=[DateTime]::UtcNow.AddSeconds(10)
    while ((Field 'files').Items.Count -ne 3 -and [DateTime]::UtcNow -lt $deadline) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 30 }
    $files=Field 'files'; Assert ($files.Items.Count -eq 3 -and $files.Columns.Count -eq 11) 'Library table did not load'
    Assert ($files.Items[0].SubItems[2].Text -eq '10') 'Initial score order or count display failed'
    (Field 'performerFilter').SelectedItem='Bob'
    Assert ($files.Items.Count -eq 2) 'UI performer filter failed'
    $panel.ShowVideo($rows[0].FilePath)
    (Field 'performers').Text='Alice'
    Assert ($panel.SaveEdits()) 'Editor save failed'
    Assert ($files.Items.Count -eq 1) 'Edited cast did not refresh active filter'
    (Field 'performerFilter').SelectedIndex=0
    (Field 'sortBy').SelectedIndex=[int][CodeMonkeyPlayer.LibrarySort]::PlayCount
    (Field 'descending').Checked=$false
    Assert ($files.Items[0].SubItems[2].Text -eq '0') 'Ascending UI order failed'
    $store.RecordWatch($rows[2].FilePath,$now) | Out-Null
    $panel.PlaybackRecorded($rows[2].FilePath)
    Assert ($files.Items[0].SubItems[2].Text -eq '1') 'Playback did not refresh list count'
    (Field 'sortBy').SelectedIndex=[int][CodeMonkeyPlayer.LibrarySort]::Score
    (Field 'descending').Checked=$true
    [Windows.Forms.Application]::DoEvents()
    $bitmap=[Drawing.Bitmap]::new($hostForm.Width,$hostForm.Height)
    try { $hostForm.DrawToBitmap($bitmap,[Drawing.Rectangle]::new(0,0,$hostForm.Width,$hostForm.Height)); $bitmap.Save((Join-Path $PSScriptRoot 'library-sort-preview.png')) } finally { $bitmap.Dispose() }
} finally { $hostForm.Dispose() }
Write-Output 'PASS: all sort fields/directions, numeric order, missing ratings, multi-performer persistence/filtering, legacy data, table display, live edits and playback updates.'
