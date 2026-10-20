param(
    [string]$Bin = (Join-Path $PSScriptRoot '../Ched/bin/Debug'),
    [string]$Output = (Join-Path $PSScriptRoot '../../_repro/chart-image-perspective'),
    [switch]$Baseline
)
$ErrorActionPreference = 'Stop'
$Bin = (Resolve-Path $Bin).Path
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
foreach ($name in 'Newtonsoft.Json.dll', 'Ched.Core.dll', 'Ched.Drawing.dll', 'Ched.Plugins.dll', 'System.Reactive.dll', 'onEDitor.exe') {
    [Reflection.Assembly]::LoadFrom((Join-Path $Bin $name)) | Out-Null
}
[IO.Directory]::CreateDirectory($Output) | Out-Null

function New-Score {
    $score = [Ched.Core.Score]::new()
    $signature = [Ched.Core.Events.TimeSignatureChangeEvent]::new()
    $signature.Numerator = 4
    $signature.DenominatorExponent = 2
    $score.Events.TimeSignatureChangeEvents.Add($signature)
    return $score
}
function New-Options {
    $options = [Ched.UI.ChartImageExporter+Options]::new()
    $options.BarsPerColumn = 1
    $options.LaneWidth = 12
    $options.Perspective = $true
    $options.PerspectiveFan = 0
    if ($Baseline) { $options.PerspectiveFan = 0.14 }
    return $options
}
function Add-Node($slide, [int]$tick, [int]$lane, [int]$width, [float]$height, [bool]$visible = $true, [bool]$curve = $false) {
    $node = [Ched.Core.Notes.AirSlideNote]::new()
    $node.Tick = $tick
    $node.SetPosition($lane, $width)
    $node.Height = $height
    $node.Visible = $visible
    $node.IsCurve = $curve
    $slide.AirSlideNotes.Add($node)
}
function Render($score, $options, [string]$name) {
    $bitmap = [Ched.UI.ChartImageExporter]::Render($score, $options)
    if ($null -eq $bitmap) { throw "Render returned no bitmap: $name" }
    $prefix = if ($Baseline) { 'before-' } else { 'after-' }
    $suffix = if ($name -eq 'flat') { if ([Environment]::Is64BitProcess) { '-x64' } else { '-x86' } } else { '' }
    $bitmap.Save((Join-Path $Output ($prefix + $name + $suffix + '.png')))
    return $bitmap
}
function Assert-Pixels($bitmap, [float]$x, [float]$y, [scriptblock]$predicate, [bool]$expected, [string]$message, [int]$radius = 2) {
    $found = $false
    for ($py = [int]$y - $radius; $py -le [int]$y + $radius; $py++) {
        for ($px = [int]$x - $radius; $px -le [int]$x + $radius; $px++) {
            if ($px -ge 0 -and $px -lt $bitmap.Width -and $py -ge 0 -and $py -lt $bitmap.Height) {
                if (& $predicate ($bitmap.GetPixel($px, $py))) { $found = $true }
            }
        }
    }
    if ($found -ne $expected) { throw $message }
}
$purple = { param($c) $c.R -gt 80 -and $c.B -gt 100 -and $c.B -gt $c.G * 1.4 }
$green = { param($c) $c.G -gt 25 -and $c.G -gt $c.R * 1.4 -and $c.G -gt $c.B * 1.4 }
$guide = { param($c) $c.G -gt 100 -and $c.G -gt $c.R * 1.4 -and $c.G -gt $c.B * 1.4 }

# The full-width relay and green surface must move together, without a ground copy.
$score = New-Score
$slide = [Ched.Core.Notes.AirSlide]::new()
$slide.StartTick = 480
$slide.SetStartPosition(4, 6)
$slide.StartHeight = 15
Add-Node $slide 1440 4 6 15
$score.Notes.AirSlides.Add($slide)
$options = New-Options
$bitmap = Render $score $options 'airslide'
try {
    if (!$Baseline) {
        Assert-Pixels $bitmap 100 112.6 $purple $true 'Visible relay must be at its lifted height.'
        Assert-Pixels $bitmap 100 142.6 $purple $false 'Visible relay must not remain at its ground position.'
        Assert-Pixels $bitmap 100 127.6 $green $true 'Green surface must cover the lifted strip.'
        Assert-Pixels $bitmap 100 322.6 $green $false 'Green surface must not remain below the lifted start.'
        Assert-Pixels $bitmap 121.5 140 $green $true 'The projected guide line must remain connected to the relay.'
        $relayY = $bitmap.Height - 1 - (1440 + 12) * 0.2 - 30
        Assert-Pixels $bitmap 86 $relayY $purple $true 'Relay must retain its full lane width at the projected control point.' 1
        Assert-Pixels $bitmap 157 $relayY $purple $true 'Relay must retain its full lane width at the projected control point.' 1
        Assert-Pixels $bitmap 121.5 100 $green $false 'A projected control point must not add a raised square cap.' 1
        $fill = $bitmap.GetPixel(100, 200)
        if ($fill.A -ne 255 -or $fill.G -ge 100) { throw 'Translucent surface must be composited onto the black export background.' }
        if ($bitmap.GetPixel(10, 200).ToArgb() -ne [Drawing.Color]::Black.ToArgb()) { throw 'Perspective export background must be opaque black.' }
    }
} finally { $bitmap.Dispose() }

# Connect a bound parent note to the lifted start using the ribbon's guide color.
$parentScore = New-Score
$parent = [Ched.Core.Notes.Tap]::new()
$parent.Tick = 480
$parent.SetPosition(4, 6)
$parentScore.Notes.Taps.Add($parent)
$bound = [Ched.Core.Notes.AirSlide]::new($parent)
$bound.StartHeight = 15
Add-Node $bound 1440 6 6 25
$parentScore.Notes.AirSlides.Add($bound)
$parentOptions = New-Options
$parentOptions.PerspectiveFan = 0.5
$bitmap = Render $parentScore $parentOptions 'parent-connection'
try {
    if (!$Baseline) {
        Assert-Pixels $bitmap 118 317.6 $guide $true 'Parent note must connect to the lifted ribbon start, including its fan offset.'
        Assert-Pixels $bitmap 100 322.6 $green $false 'The parent connection must not restore the old flat green surface.'
    }
} finally { $bitmap.Dispose() }

# The connector still crosses a column whose ribbon itself is already above it.
$bound.StartHeight = 300
$bound.AirSlideNotes[0].Height = 300
$parentOptions.PerspectiveFan = 0
$bitmap = Render $parentScore $parentOptions 'parent-connection-clipped'
try {
    if (!$Baseline) {
        Assert-Pixels $bitmap 121.5 317.6 $guide $true 'A clipped ribbon must keep the visible portion of its parent guide.'
    }
} finally { $bitmap.Dispose() }

# Every generated Crush block uses its interpolated height, including the endpoints.
$crushScore = New-Score
$crush = [Ched.Core.Notes.Crush]::new()
$crush.QuantizeTick = 480
$lane = [Ched.Core.Notes.CrushLane]::new()
$lane.StartTick = 480
$lane.EndTick = 1440
$lane.StartLaneIndex = 5
$lane.EndLaneIndex = 5
$lane.StartWidth = 6
$lane.EndWidth = 6
$lane.StartHeight = 10
$lane.EndHeight = 20
$crush.CrushLanes.Add($lane)
$crushScore.Notes.Crushes.Add($crush)
$bitmap = Render $crushScore $options 'crush'
try {
    if (!$Baseline) {
        foreach ($point in @(@(480, 10), @(960, 15), @(1440, 20))) {
            $flatY = 431 - ($point[0] + 12) * 0.2
            Assert-Pixels $bitmap 115 ($flatY - 2 * $point[1]) $purple $true 'Crush block must use its interpolated height.'
            Assert-Pixels $bitmap 115 $flatY $purple $false 'Crush block must not retain a flat duplicate.'
        }
        if ($crush.GeneratedNotes.Count -ne 0) { throw 'Export must not replace the source Crush node cache.' }
    }
} finally { $bitmap.Dispose() }

# QuantizeTick=0 still renders a projected, colored guide without generated blocks.
$crush.QuantizeTick = 0
$lane.LaneColor = [Drawing.Color]::Orange
$bitmap = Render $crushScore $options 'crush-guide'
try {
    if (!$Baseline) {
        $orange = { param($c) $c.R -gt 150 -and $c.G -gt 60 -and $c.B -lt 60 }
        Assert-Pixels $bitmap 134.5 206.6 $orange $true 'A Crush with no generated blocks must retain its lifted guide and lane color.'
        Assert-Pixels $bitmap 134.5 322 $orange $false 'A Crush guide must not remain on the ground plane.'
    }
} finally { $bitmap.Dispose() }

# Quantized block centers can differ from the mathematical lane midpoint.
$lane.StartLaneIndex = 2
$lane.EndLaneIndex = 9
$lane.StartWidth = 4
$lane.EndWidth = 4
$lane.StartHeight = 0
$lane.EndHeight = 0
$crush.QuantizeTick = 480
$bitmap = Render $crushScore $options 'crush-centers'
try {
    if (!$Baseline) {
        Assert-Pixels $bitmap 119 243 $orange $true 'Crush guide must connect the quantized block centers.' 1
    }
} finally { $bitmap.Dispose() }

# A node before the next column's head can still project into that column.
$crossScore = New-Score
$crossSlide = [Ched.Core.Notes.AirSlide]::new()
$crossSlide.StartTick = 960
$crossSlide.SetStartPosition(4, 6)
$crossSlide.StartHeight = 40
Add-Node $crossSlide 1800 4 6 40
Add-Node $crossSlide 2400 4 6 40
$crossScore.Notes.AirSlides.Add($crossSlide)
$bitmap = Render $crossScore $options 'columns'
try {
    if (!$Baseline) {
        if ($bitmap.Width -ne 534) { throw 'Cross-column render must include both columns.' }
        Assert-Pixels $bitmap 367 372.6 $purple $true 'A lifted relay crossing the column head must remain visible.'
        Assert-Pixels $bitmap 367 310 $green $true 'Cross-column surface must remain connected.'
    }
} finally { $bitmap.Dispose() }

# The final raised relay must not disappear beyond the last planned column.
$terminalScore = New-Score
$terminalSlide = [Ched.Core.Notes.AirSlide]::new()
$terminalSlide.StartTick = 1500
$terminalSlide.SetStartPosition(4, 3)
$terminalSlide.StartHeight = 15
Add-Node $terminalSlide 1800 10 3 120
$terminalScore.Notes.AirSlides.Add($terminalSlide)
$terminalCrush = [Ched.Core.Notes.Crush]::new()
$terminalCrush.QuantizeTick = 60
$terminalLane = [Ched.Core.Notes.CrushLane]::new()
$terminalLane.StartTick = 1500
$terminalLane.EndTick = 1800
$terminalLane.StartLaneIndex = 0
$terminalLane.EndLaneIndex = 0
$terminalLane.StartWidth = 3
$terminalLane.EndWidth = 3
$terminalLane.StartHeight = 15
$terminalLane.EndHeight = 120
$terminalCrush.CrushLanes.Add($terminalLane)
$terminalScore.Notes.Crushes.Add($terminalCrush)
$bitmap = Render $terminalScore $options 'terminal-height'
try {
    if (!$Baseline) {
        if ($bitmap.Width -ne 534) { throw 'Column planning must include the final projected height.' }
        $relayY = $bitmap.Height - 1 - (1800 - (1920 - 12)) * 0.2 - 2 * 120
        Assert-Pixels $bitmap 445 $relayY $purple $true 'The final raised relay must remain visible in the next column.'
        Assert-Pixels $bitmap 322 $relayY $purple $true 'The final raised Crush block must remain visible in the next column.'
    }
} finally { $bitmap.Dispose() }

# Falling height can reverse projected Y; the surface must follow tick order.
$foldScore = New-Score
$foldSlide = [Ched.Core.Notes.AirSlide]::new()
$foldSlide.StartTick = 480
$foldSlide.SetStartPosition(0, 3)
$foldSlide.StartHeight = 120
Add-Node $foldSlide 960 6 3 0
Add-Node $foldSlide 1440 12 3 15
$foldScore.Notes.AirSlides.Add($foldSlide)
$bitmap = Render $foldScore $options 'falling-height'
try {
    if (!$Baseline) {
        Assert-Pixels $bitmap 80 160 $green $true 'Falling height must preserve the first projected surface segment.'
        Assert-Pixels $bitmap 175 160 $green $true 'Falling height must preserve the second projected surface segment.'
        Assert-Pixels $bitmap 135 160 $green $false 'The surface must not bridge unrelated segments after sorting by projected Y.'
        Assert-Pixels $bitmap 167 104 $green $false 'The surface must not connect the start directly to the final relay.'
        Assert-Pixels $bitmap 121 236.6 $purple $true 'A zero-height relay must remain attached to the turning point.'
        Assert-Pixels $bitmap 197 112.6 $purple $true 'The final relay must match the projected surface endpoint.'
    }
} finally { $bitmap.Dispose() }

# Curve baking must retain height and leave the input geometry untouched.
$curveScore = New-Score
$curveSlide = [Ched.Core.Notes.AirSlide]::new()
$curveSlide.StartTick = 480
$curveSlide.SetStartPosition(4, 6)
$curveSlide.StartHeight = 0
Add-Node $curveSlide 960 8 6 40 $true $true
Add-Node $curveSlide 1440 4 6 0
$curveScore.Notes.AirSlides.Add($curveSlide)
$bitmap = Render $curveScore $options 'curve'
try {
    if (!$Baseline) {
        Assert-Pixels $bitmap 147.5 196.6 $guide $true 'Curve guide must use the baked quadratic height at its midpoint.'
        if ($curveSlide.AirSlideNotes.Count -ne 2 -or !$curveSlide.AirSlideNotes[0].IsCurve) {
            throw 'Perspective export must not replace the input curve nodes.'
        }
    }
} finally { $bitmap.Dispose() }

# A fan factor must project both edges as well as the center.
$options.PerspectiveFan = 0.5
$bitmap = Render $score $options 'fan'
try {
    if (!$Baseline) {
        Assert-Pixels $bitmap 76 112.6 $purple $true 'Relay left edge must follow the fan projection.'
        Assert-Pixels $bitmap 167 112.6 $purple $true 'Relay right edge must follow the fan projection.'
        Assert-Pixels $bitmap 78 127.6 $green $true 'Green left edge must use the same fan as the relay.'
        Assert-Pixels $bitmap 167 127.6 $green $true 'Green right edge must use the same fan as the relay.'
    }
} finally { $bitmap.Dispose() }

# Fan projection can move the ribbon beyond the fixed lane margins.
$wideScore = New-Score
$wideSlide = [Ched.Core.Notes.AirSlide]::new()
$wideSlide.StartTick = 480
$wideSlide.SetStartPosition(0, 16)
$wideSlide.StartHeight = 20
Add-Node $wideSlide 1440 0 16 20
$wideScore.Notes.AirSlides.Add($wideSlide)
$wideOptions = New-Options
$wideOptions.PerspectiveFan = 0.5
$bitmap = Render $wideScore $wideOptions 'wide-projection'
try {
    if (!$Baseline) {
        if ($bitmap.Width -le 267) { throw 'Export margins must include the full projected width.' }
        $margin = ($bitmap.Width - 207) / 2
        $relayY = $bitmap.Height - 1 - (1440 + 12) * 0.2 - 2 * 20
        Assert-Pixels $bitmap ($margin - 75) $relayY $purple $true 'The lifted relay left edge must not be clipped.' 1
        Assert-Pixels $bitmap ($margin + 285) $relayY $purple $true 'The lifted relay right edge must not be clipped.' 1
        Assert-Pixels $bitmap ($margin - 75) 125 $green $true 'The projected green surface left edge must remain visible.' 1
        Assert-Pixels $bitmap ($margin + 285) 125 $green $true 'The projected green surface right edge must remain visible.' 1
    }
} finally { $bitmap.Dispose() }

# A visual fixture with varying height/width, outlined relays, and dense Crush blocks.
$example = New-Score
$ribbon = [Ched.Core.Notes.AirSlide]::new()
$ribbon.StartTick = 240
$ribbon.SetStartPosition(0, 5)
$ribbon.StartHeight = 0
Add-Node $ribbon 480 0 5 4 $false
Add-Node $ribbon 720 1 6 8 $false
Add-Node $ribbon 960 2 7 14 $false
Add-Node $ribbon 1200 4 8 28 $false
Add-Node $ribbon 1440 5 8 40 $true
$example.Notes.AirSlides.Add($ribbon)
$exampleCrush = [Ched.Core.Notes.Crush]::new()
$exampleCrush.QuantizeTick = 60
$exampleLane = [Ched.Core.Notes.CrushLane]::new()
$exampleLane.StartTick = 600
$exampleLane.EndTick = 1380
$exampleLane.StartLaneIndex = 1
$exampleLane.EndLaneIndex = 10
$exampleLane.StartWidth = 3
$exampleLane.EndWidth = 3
$exampleLane.StartHeight = 4
$exampleLane.EndHeight = 30
$exampleCrush.CrushLanes.Add($exampleLane)
$example.Notes.Crushes.Add($exampleCrush)
$visualOptions = New-Options
$visualOptions.PerspectiveFan = 0.14
$bitmap = Render $example $visualOptions 'example'
$bitmap.Dispose()

# Flat mode is checked against a bitmap captured before the implementation changed.
$options.Perspective = $false
$bitmap = Render $score $options 'flat'
try {
    # Compare the same process architecture: x86's JIT can round column heights
    # differently from x64 before Ceiling, even with identical source code.
    $flatBaselineName = if ([Environment]::Is64BitProcess) { 'before-flat-x64.png' } else { 'before-flat-x86.png' }
    $beforePath = Join-Path $Output $flatBaselineName
    if (!$Baseline -and (Test-Path $beforePath)) {
        $before = [Drawing.Bitmap]::new($beforePath)
        try {
            if ($before.Size -ne $bitmap.Size) { throw 'Flat export dimensions changed.' }
            for ($y = 0; $y -lt $bitmap.Height; $y++) {
                for ($x = 0; $x -lt $bitmap.Width; $x++) {
                    if ($before.GetPixel($x, $y).ToArgb() -ne $bitmap.GetPixel($x, $y).ToArgb()) {
                        throw "Flat export changed at ($x, $y)."
                    }
                }
            }
        } finally { $before.Dispose() }
    }
} finally { $bitmap.Dispose() }
Write-Output "Chart image perspective checks passed. Images: $Output"
