# Run after building Ched.sln with Configuration=Debug and Platform=x86.
$ErrorActionPreference = 'Stop'
if ([Environment]::Is64BitProcess) {
    & "$env:WINDIR/SysWOW64/WindowsPowerShell/v1.0/powershell.exe" -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath
    exit $LASTEXITCODE
}

$bin = Join-Path $PSScriptRoot '../Ched/bin/x86/Debug'
Add-Type -Path (Join-Path $bin 'Newtonsoft.Json.dll')
Add-Type -Path (Join-Path $bin 'Ched.Core.dll')
[Reflection.Assembly]::LoadFrom((Join-Path $bin 'onEDitor.exe')) | Out-Null

function Assert-Equal($actual, $expected, $message) {
    if ($actual -cne $expected) { throw "$message`nExpected: $expected`nActual: $actual" }
}
function Import-Ugc([string]$text) {
    $stream = [IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($text))
    try { ([Ched.Components.Importer.UgcImporter]::new()).Import($stream) }
    finally { $stream.Dispose() }
}
function Export-Notes($book) {
    $stream = [IO.MemoryStream]::new()
    try {
        ([Ched.Components.Exporter.UgcExporter]::new()).Export($stream, $book)
        (([Text.Encoding]::UTF8.GetString($stream.ToArray()) -split '\r?\n') | Where-Object { $_.StartsWith('#') }) -join "`n"
    }
    finally { $stream.Dispose() }
}

# Note section from the supplied Margrete example.
$expected = @"
#0'960:t64
#0'960:H64N
#960>s
#1680>s
#2160>s
#3600>s
#3840>s
#4320>s
#4800>s
#1'720:C14281,0
#3120>c1228
"@ -replace '\r\n', "`n"
$book = Import-Ugc ("@TICKS`t480`n@ENDHEAD`n" + $expected)
Assert-Equal $book.Score.Notes.AirActions[0].ActionNotes.Count 7 'Import must retain all seven action nodes.'
Assert-Equal (Export-Notes $book) $expected 'Example note data must round-trip exactly.'
Assert-Equal (Export-Notes ($book.Clone())) $expected 'Cloning before export must retain nodes and red color.'

# Export must sort action nodes and convert every offset to the fixed UGC resolution.
$book.Score.TicksPerBeat = 960
$book.Score.Notes.Taps[0].Tick *= 2
$action = $book.Score.Notes.AirActions[0]
foreach ($note in $action.ActionNotes) { $note.Offset *= 2 }
$action.ActionNotes.Reverse()
$lane = $book.Score.Notes.Crushes[0].CrushLanes[0]
$lane.StartTick *= 2
$lane.EndTick *= 2
Assert-Equal (Export-Notes $book) $expected 'Unsorted nodes at 960 ticks per beat must export identically.'

# A following action and a hold must keep their own relay markers.
$separate = @"
#0'0:t04
#0'0:H04N
#120>s
#240>s
#0'480:t44
#0'480:H44N
#360>s
#0'960:h84U
#480>s
"@ -replace '\r\n', "`n"
$other = Import-Ugc ("@ENDHEAD`n" + $separate)
Assert-Equal $other.Score.Notes.AirActions.Count 2 'Both actions must be imported.'
Assert-Equal $other.Score.Notes.AirActions[1].ActionNotes.Count 1 'The hold end must not become an action node.'
Assert-Equal (Export-Notes $other) $separate 'Single-node actions and holds must remain unchanged.'

# Red set through either the editor helper or an ARGB value must use color id 1.
$lane = $book.Score.Notes.Crushes[0].CrushLanes[0]
$lane.LaneColor = [Drawing.Color]::FromArgb(255, 255, 0, 0)
Assert-Equal (Export-Notes $book) $expected 'ARGB red must export as color id 1.'
[Ched.Core.Notes.LaneColorHelper]::SetNoteColorFromUgc($lane, [char]'1')
Assert-Equal (Export-Notes $book) $expected 'Palette red must export as color id 1.'
# Pink and white must remain distinct through import, editor color selection,
# raw ARGB values, and the clone used before export.
foreach ($case in @(@('Pink', 'C', 'PNK'), @('White', 'D', 'GRY'))) {
    $name = $case[0]
    $code = $case[1]
    $colorExpected = $expected.Replace('C14281,0', ('C1428' + $code + ',0'))
    $colorBook = Import-Ugc ("@TICKS`t480`n@ENDHEAD`n" + $colorExpected)
    Assert-Equal (Export-Notes $colorBook) $colorExpected "$name must round-trip as $code."
    $colorLane = $colorBook.Score.Notes.Crushes[0].CrushLanes[0]
    [Ched.Core.Notes.LaneColorHelper]::SetNoteColor($colorLane, [Ched.Core.Notes.LaneColorHelper]::FromDisplayName($name))
    Assert-Equal (Export-Notes ($colorBook.Clone())) $colorExpected "Editor-selected $name must export as $code after cloning."
    $colorLane.LaneColor = [Drawing.Color]::FromArgb($colorLane.LaneColor.ToArgb())
    Assert-Equal (Export-Notes ($colorBook.Clone())) $colorExpected "ARGB $name must export as $code."
    [Ched.Core.Notes.LaneColorHelper]::SetNoteColorFromC2s($colorLane, $case[2])
    Assert-Equal (Export-Notes ($colorBook.Clone())) $colorExpected "C2S $($case[2]) must export as $code."
}
Write-Output 'PASS: UGC nodes, ordering, tick conversion, clone, red/pink/white crushlines, and relay isolation.'
