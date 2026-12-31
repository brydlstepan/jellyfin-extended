# Checks the built plugin against a throwaway Jellyfin 12 server, using generated clips.
# Needs Docker and PowerShell 7. Build the plugin to artifacts/plugin first.
param(
    [string]$Image = 'jellyfin/jellyfin:12.4',
    [int]$Port = 18098
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/../.."
$work = Join-Path $root 'artifacts/real-server'
$container = 'jellyfin-extended-test'
$base = "http://127.0.0.1:$Port"
$user = 'tester'
$password = [guid]::NewGuid().ToString('N')
$script:failures = 0

function Pass-Fail($name, $ok, $detail) {
    if (-not $ok) { $script:failures++ }
    '{0} {1,-52} {2}' -f ($(if ($ok) { 'PASS' } else { 'FAIL' })), $name, $detail
}

# Adds a Dolby Vision profile 8.1 record to an HDR10 MP4 whose moov box follows its mdat,
# because ffmpeg can't create one without an existing Dolby Vision source.
function Add-DolbyVisionRecord($path) {
    $bytes = [IO.File]::ReadAllBytes($path)
    $record = [byte[]](0, 0, 0, 32) + [Text.Encoding]::ASCII.GetBytes('dvcC') + [byte[]](1, 0, 0x10, 0x35, 0x10) + (New-Object byte[] 19)
    $containers = 'moov', 'trak', 'mdia', 'minf', 'stbl'

    function Find-Box($start, $end, $type) {
        $at = $start
        while ($at + 8 -le $end) {
            $size = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($bytes, $at))
            if ([Text.Encoding]::ASCII.GetString($bytes, $at + 4, 4) -eq $type) { return @($at, $size) }
            $at += $size
        }
        throw "No $type box"
    }

    $parents = @()
    $start = 0; $end = $bytes.Length
    foreach ($type in $containers) {
        $box = Find-Box $start $end $type
        $parents += $box[0]
        $start = $box[0] + 8; $end = $box[0] + $box[1]
    }

    $stsd = Find-Box $start $end 'stsd'
    $entry = $stsd[0] + 16
    $entrySize = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($bytes, $entry))
    $insertAt = $entry + $entrySize
    foreach ($offset in ($parents + $stsd[0] + $entry)) {
        $size = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($bytes, $offset)) + $record.Length
        [Array]::Copy([BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder([int]$size)), 0, $bytes, $offset, 4)
    }

    [IO.File]::WriteAllBytes($path, [byte[]]($bytes[0..($insertAt - 1)] + $record + $bytes[$insertAt..($bytes.Length - 1)]))
}

function Auth($device, $token) {
    $header = "MediaBrowser Client=`"real-server-test`", Device=`"$device`", DeviceId=`"$device`", Version=`"1.0`""
    if ($token) { $header += ", Token=`"$token`"" }
    @{ Authorization = $header }
}

function Call($method, $path, $headers, $body) {
    $request = @{ Method = $method; Uri = "$base$path"; Headers = $headers; ContentType = 'application/json'; TimeoutSec = 60 }
    if ($null -ne $body) { $request.Body = $body | ConvertTo-Json -Depth 12 }

    # While the server starts, it answers 503 with a holding page or drops the connection.
    foreach ($attempt in 1..30) {
        try { return Invoke-RestMethod @request }
        catch {
            $response = $_.Exception.Response
            if (($response -and [int]$response.StatusCode -ne 503) -or $attempt -eq 30) { throw }
            Start-Sleep 2
        }
    }
}

function Wait-Server {
    foreach ($attempt in 1..60) {
        try { if ((Invoke-RestMethod "$base/System/Info/Public" -TimeoutSec 3).Version) { return } } catch { }
        Start-Sleep 2
    }

    throw 'The server did not start'
}

function Login($device) { (Call POST '/Users/AuthenticateByName' (Auth $device) @{ Username = $user; Pw = $password }).AccessToken }

# Like a browser: range rules for each codec it can play.
function Web-Profile {
    @{
        MaxStreamingBitrate = 120000000
        DirectPlayProfiles = @(@{ Container = 'mp4,m4v'; Type = 'Video'; VideoCodec = 'hevc,h264'; AudioCodec = 'aac' })
        TranscodingProfiles = @(@{ Container = 'ts'; Type = 'Video'; AudioCodec = 'aac'; VideoCodec = 'h264'; Context = 'Streaming'; Protocol = 'hls'; MaxAudioChannels = '2'; BreakOnNonKeyFrames = $true })
        CodecProfiles = @(
            @{ Type = 'Video'; Codec = 'hevc'; Conditions = @(@{ Condition = 'EqualsAny'; Property = 'VideoRangeType'; Value = 'SDR|HDR10|HLG|DOVIWithHDR10'; IsRequired = $false }) },
            @{ Type = 'Video'; Codec = 'h264'; Conditions = @(@{ Condition = 'EqualsAny'; Property = 'VideoRangeType'; Value = 'SDR'; IsRequired = $false }) }
        )
        SubtitleProfiles = @()
    }
}

# Like the Android app: no range rules at all.
function App-Profile {
    $profile = Web-Profile
    $profile.CodecProfiles = @()
    $profile
}

# Like a client that can also receive HEVC, so a copy of the HDR video would be possible.
function Hevc-Profile {
    $profile = Web-Profile
    $profile.TranscodingProfiles = @(@{ Container = 'mp4'; Type = 'Video'; AudioCodec = 'aac'; VideoCodec = 'hevc,h264'; Context = 'Streaming'; Protocol = 'hls'; MaxAudioChannels = '2'; BreakOnNonKeyFrames = $true })
    $profile
}

function Playback($device, $item, $deviceProfile) {
    $body = @{ UserId = $script:userId; IsPlayback = $true; MaxStreamingBitrate = 120000000 }
    if ($deviceProfile) { $body.DeviceProfile = $deviceProfile }
    (Call POST "/Items/$item/PlaybackInfo" (Auth $device (Login $device)) $body).MediaSources[0]
}

function Is-Transcoded($source) { [bool]$source.TranscodingUrl -and -not $source.SupportsDirectPlay }

function Expect-Playback($name, $device, $item, $deviceProfile, $transcoded) {
    $source = Playback $device $item $deviceProfile
    Pass-Fail $name ((Is-Transcoded $source) -eq $transcoded) "directPlay=$($source.SupportsDirectPlay) transcode=$([bool]$source.TranscodingUrl)"
}

function Expect-ScreenPlayback($name, $device, $item, $screen, $transcoded) {
    $headers = (Auth $device (Login $device)) + @{ 'X-Extended-Screen' = $screen }
    $source = (Call POST "/Items/$item/PlaybackInfo" $headers @{ UserId = $script:userId; IsPlayback = $true; MaxStreamingBitrate = 120000000; DeviceProfile = (Web-Profile) }).MediaSources[0]
    Pass-Fail $name ((Is-Transcoded $source) -eq $transcoded) "directPlay=$($source.SupportsDirectPlay) transcode=$([bool]$source.TranscodingUrl)"
}

# Reads the raw response, as Invoke-WebRequest would hide any compression.
function Get-Raw($path, $headers) {
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AutomaticDecompression = [Net.DecompressionMethods]::None
    $client = [Net.Http.HttpClient]::new($handler)
    try {
        $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Get, "$base$path")
        foreach ($name in $headers.Keys) { $request.Headers.TryAddWithoutValidation($name, $headers[$name]) | Out-Null }
        $response = $client.Send($request)
        $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        if ($response.Content.Headers.ContentEncoding -contains 'gzip') {
            $bytes = [IO.MemoryStream]::new($response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult())
            $text = [IO.StreamReader]::new([IO.Compression.GZipStream]::new($bytes, [IO.Compression.CompressionMode]::Decompress)).ReadToEnd()
        }
        [pscustomobject]@{
            Status = [int]$response.StatusCode
            Encoding = $response.Content.Headers.ContentEncoding -join ','
            Length = $response.Content.Headers.ContentLength
            Type = [string]$response.Content.Headers.ContentType
            Text = $text
        }
    }
    finally { $client.Dispose() }
}

function Set-Mode($device, $mode) { Call POST "/Extended/Hdr/Device?mode=$mode" (Auth $device (Login $device)) $null | Out-Null }
function Get-Mode($device) { (Call GET '/Extended/Hdr/Device' (Auth $device (Login $device)) $null).Mode }

function Get-StatusCode($method, $path, $headers, $body) {
    $request = @{ Method = $method; Uri = "$base$path"; SkipHttpErrorCheck = $true; ContentType = 'application/json' }
    if ($headers) { $request.Headers = $headers }
    if ($body) { $request.Body = $body }
    [int](Invoke-WebRequest @request).StatusCode
}

if (-not (Test-Path (Join-Path $root 'artifacts/plugin/meta.json'))) { throw 'Build the plugin to artifacts/plugin first' }

docker stop $container 2>$null | Out-Null
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
$version = (Get-Content (Join-Path $root 'artifacts/plugin/meta.json') -Raw | ConvertFrom-Json).version
$pluginDir = Join-Path $work "config/plugins/JellyfinExtended_$version"
$media = Join-Path $work 'media'
New-Item -ItemType Directory -Force $pluginDir, $media, (Join-Path $work 'cache') | Out-Null
Copy-Item (Join-Path $root 'artifacts/plugin/Jellyfin.Plugin.Extended.dll'), (Join-Path $root 'artifacts/plugin/meta.json') $pluginDir

docker run -d --rm --name $container -p "127.0.0.1:${Port}:8096" -v "$work/config:/config" -v "$work/cache:/cache" -v "${media}:/media" $Image | Out-Null
try {
    # Generate the clips with the server's own ffmpeg.
    $ffmpeg = 'docker', 'exec', $container, '/usr/lib/jellyfin-ffmpeg/ffmpeg', '-v', 'error', '-y', '-f', 'lavfi', '-i', 'testsrc2=size=640x360:rate=24:duration=2', '-f', 'lavfi', '-i', 'anullsrc=r=48000:cl=stereo', '-shortest', '-c:a', 'aac'
    & $ffmpeg[0] $ffmpeg[1..($ffmpeg.Length - 1)] -pix_fmt yuv420p -c:v libx264 /media/ClipSdr.mp4
    $hdr = '-pix_fmt', 'yuv420p10le', '-c:v', 'libx265', '-tag:v', 'hvc1', '-x265-params', 'log-level=error:hdr10=1:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:master-display=G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1):max-cll=1000,400', '-color_primaries', 'bt2020', '-color_trc', 'smpte2084', '-colorspace', 'bt2020nc'
    & $ffmpeg[0] $ffmpeg[1..($ffmpeg.Length - 1)] @hdr /media/ClipHdr.mp4
    & $ffmpeg[0] $ffmpeg[1..($ffmpeg.Length - 1)] @hdr /media/ClipDolbyVision.mp4
    Add-DolbyVisionRecord (Join-Path $media 'ClipDolbyVision.mp4')

    Wait-Server
    Call POST '/Startup/Configuration' (Auth 'setup') @{ UICulture = 'en-US'; MetadataCountryCode = 'US'; PreferredMetadataLanguage = 'en' } | Out-Null
    Call GET '/Startup/User' (Auth 'setup') $null | Out-Null
    Call POST '/Startup/User' (Auth 'setup') @{ Name = $user; Password = $password } | Out-Null
    Call POST '/Startup/Complete' (Auth 'setup') $null | Out-Null

    $admin = Auth 'admin' (Login 'admin')
    Invoke-RestMethod -Method POST -Uri "$base/Library/VirtualFolders?name=Clips&collectionType=movies&refreshLibrary=true" -Headers $admin -ContentType 'application/json' -Body '{"LibraryOptions":{"PathInfos":[{"Path":"/media"}]}}' | Out-Null
    # A scan already running at startup can miss the new library, so keep asking for one.
    foreach ($attempt in 1..40) {
        if ($attempt % 5 -eq 1) { Call POST '/Library/Refresh' $admin $null | Out-Null }
        Start-Sleep 3
        $items = @((Call GET '/Items?recursive=true&includeItemTypes=Movie&fields=MediaStreams' $admin $null).Items)
        if ($items.Count -ge 3) { break }
    }

    if ($items.Count -lt 3) { throw "The library scan found $($items.Count) of 3 clips" }

    $range = { param($name) ($items | Where-Object Name -eq $name).MediaStreams | Where-Object Type -eq 'Video' | Select-Object -First 1 -ExpandProperty VideoRangeType }
    $sdr = ($items | Where-Object Name -eq 'ClipSdr').Id
    $hdr10 = ($items | Where-Object Name -eq 'ClipHdr').Id
    $dovi = ($items | Where-Object Name -eq 'ClipDolbyVision').Id
    $script:userId = (Call GET '/Users/Me' $admin $null).Id

    '--- Clips'
    Pass-Fail 'SDR clip is SDR' ((& $range 'ClipSdr') -eq 'SDR') (& $range 'ClipSdr')
    Pass-Fail 'HDR clip is HDR10' ((& $range 'ClipHdr') -eq 'HDR10') (& $range 'ClipHdr')
    Pass-Fail 'Dolby Vision clip is DOVIWithHDR10' ((& $range 'ClipDolbyVision') -eq 'DOVIWithHDR10') (& $range 'ClipDolbyVision')

    '--- Before any setting: direct play'
    Expect-Playback 'Auto, web profile, HDR10' 'other' $hdr10 (Web-Profile) $false
    Expect-Playback 'Auto, web profile, Dolby Vision' 'other' $dovi (Web-Profile) $false
    Expect-Playback 'Auto, app profile, HDR10' 'other' $hdr10 (App-Profile) $false
    Expect-Playback 'Auto, app profile, Dolby Vision' 'other' $dovi (App-Profile) $false
    Pass-Fail 'New devices use Auto' ((Get-Mode 'off') -eq 'Auto') (Get-Mode 'off')

    '--- HDR off'
    Set-Mode 'off' 'Off'
    Pass-Fail 'The setting is saved' ((Get-Mode 'off') -eq 'Off') (Get-Mode 'off')
    Expect-Playback 'HDR off, web profile, HDR10' 'off' $hdr10 (Web-Profile) $true
    Expect-Playback 'HDR off, web profile, Dolby Vision' 'off' $dovi (Web-Profile) $true
    Expect-Playback 'HDR off, app profile, HDR10' 'off' $hdr10 (App-Profile) $true
    Expect-Playback 'HDR off, app profile, Dolby Vision' 'off' $dovi (App-Profile) $true
    Expect-Playback 'HDR off, web profile, SDR film not affected' 'off' $sdr (Web-Profile) $false
    Expect-Playback 'HDR off, app profile, SDR film not affected' 'off' $sdr (App-Profile) $false
    Expect-Playback 'Another device not affected' 'other' $hdr10 (Web-Profile) $false

    '--- HDR off, HEVC transcode target'
    $source = Playback 'off' $hdr10 (Hevc-Profile)
    Pass-Fail 'The output range is SDR' ($source.TranscodingUrl -match 'hevc-rangetype=SDR') (($source.TranscodingUrl -split '[?&]' | Where-Object { $_ -match 'rangetype' }) -join ' ')
    Pass-Fail 'The reason is the video range' ($source.TranscodingUrl -match 'VideoRangeTypeNotSupported') (($source.TranscodingUrl -split '[?&]' | Where-Object { $_ -match 'TranscodeReasons' }) -join ' ')

    '--- HDR off, chunked request'
    $chunked = Invoke-RestMethod -Method POST -Uri "$base/Items/$hdr10/PlaybackInfo" -Headers (Auth 'off' (Login 'off')) -ContentType 'application/json' -TransferEncoding chunked -Body (@{ UserId = $script:userId; IsPlayback = $true; MaxStreamingBitrate = 120000000; DeviceProfile = (Web-Profile) } | ConvertTo-Json -Depth 12)
    Pass-Fail 'A request with no length still transcodes' (Is-Transcoded $chunked.MediaSources[0]) "directPlay=$($chunked.MediaSources[0].SupportsDirectPlay)"

    '--- HDR off, real transcode'
    $encoding = Call GET '/System/Configuration/encoding' $admin $null
    $encoding.EnableTonemapping = $true
    Call POST '/System/Configuration/encoding' $admin $encoding | Out-Null
    foreach ($target in @(@{ Name = 'H.264'; Profile = (Web-Profile) }, @{ Name = 'HEVC'; Profile = (Hevc-Profile) })) {
        $logsBefore = @(Get-ChildItem (Join-Path $work 'config/log') -Filter 'FFmpeg.Transcode*').Name
        $source = Playback 'off' $hdr10 $target.Profile
        $master = [Uri]::new([Uri]$base, $source.TranscodingUrl)
        $variant = [Uri]::new($master, ((Invoke-RestMethod $master) -split "`n" | Where-Object { $_.Trim() -and $_ -notmatch '^#' } | Select-Object -First 1).Trim())
        $segment = [Uri]::new($variant, ((Invoke-RestMethod $variant -TimeoutSec 120) -split "`n" | Where-Object { $_.Trim() -and $_ -notmatch '^#' } | Select-Object -First 1).Trim())
        $segmentStatus = [int](Invoke-WebRequest $segment -TimeoutSec 120 -SkipHttpErrorCheck).StatusCode
        Pass-Fail "$($target.Name): a transcoded segment is served" ($segmentStatus -eq 200) "status=$segmentStatus"
        $transcodeLog = Get-ChildItem (Join-Path $work 'config/log') -Filter 'FFmpeg.Transcode*' | Where-Object Name -notin $logsBefore | Get-Content -Raw
        Pass-Fail "$($target.Name): the transcode tone maps" ($transcodeLog -match 'tonemap') ([regex]::Match($transcodeLog, 'tonemap\w*=tonemap=\w+').Value)
        Pass-Fail "$($target.Name): the video is not copied" ($transcodeLog -notmatch '-codec:v:0 copy') ([regex]::Match($transcodeLog, '-codec:v:0 \S+').Value)
    }

    '--- No device profile'
    $withSetting = Playback 'off' $hdr10 $null
    $without = Playback 'other' $hdr10 $null
    Pass-Fail 'HDR off, no profile: same as an unset device' (($withSetting.SupportsDirectPlay -eq $without.SupportsDirectPlay) -and ([bool]$withSetting.TranscodingUrl -eq [bool]$without.TranscodingUrl)) "directPlay=$($withSetting.SupportsDirectPlay)"

    '--- Malformed request'
    $path = "/Items/$hdr10/PlaybackInfo"
    $offStatus = Get-StatusCode POST $path (Auth 'off' (Login 'off')) '{not json'
    $otherStatus = Get-StatusCode POST $path (Auth 'other' (Login 'other')) '{not json'
    Pass-Fail 'Same response as an unset device' ($offStatus -eq $otherStatus) "off=$offStatus other=$otherStatus"
    $logs = (docker logs $container 2>&1 | Out-String)
    Pass-Fail 'A warning is logged' ($logs -match 'HDR override skipped') ''

    '--- Sign-in'
    Pass-Fail 'Reading a setting signed out is refused' ((Get-StatusCode GET '/Extended/Hdr/Device') -eq 401) (Get-StatusCode GET '/Extended/Hdr/Device')
    Pass-Fail 'Changing a setting signed out is refused' ((Get-StatusCode POST '/Extended/Hdr/Device?mode=Off') -eq 401) (Get-StatusCode POST '/Extended/Hdr/Device?mode=Off')
    Set-Mode 'victim' 'Off'
    $intruderToken = Login 'intruder'
    Get-StatusCode POST '/Extended/Hdr/Device?mode=On' (Auth 'victim' $intruderToken) | Out-Null
    Pass-Fail "Claiming another device's ID doesn't change it" ((Get-Mode 'victim') -eq 'Off') (Get-Mode 'victim')

    '--- Bad setting requests'
    $missing = Get-StatusCode POST '/Extended/Hdr/Device' (Auth 'off' (Login 'off'))
    Pass-Fail 'No mode is refused' ($missing -eq 400) "status=$missing"
    Pass-Fail 'No mode keeps the setting' ((Get-Mode 'off') -eq 'Off') (Get-Mode 'off')
    $invalid = Get-StatusCode POST '/Extended/Hdr/Device?mode=Sometimes' (Auth 'off' (Login 'off'))
    Pass-Fail 'An unknown mode is refused' ($invalid -eq 400) "status=$invalid"

    '--- HDR on'
    Set-Mode 'on' 'On'
    Pass-Fail 'The setting is saved' ((Get-Mode 'on') -eq 'On') (Get-Mode 'on')
    Expect-Playback 'HDR on, web profile, HDR10' 'on' $hdr10 (Web-Profile) $false

    '--- Auto, reported screen'
    Expect-ScreenPlayback 'Auto, SDR screen, HDR10' 'screen' $hdr10 'sdr' $true
    Expect-ScreenPlayback 'Auto, SDR screen, Dolby Vision' 'screen' $dovi 'sdr' $true
    Expect-ScreenPlayback 'Auto, SDR screen, SDR film not affected' 'screen' $sdr 'sdr' $false
    Expect-ScreenPlayback 'Auto, the same device on an HDR screen, HDR10' 'screen' $hdr10 'hdr' $false
    Expect-ScreenPlayback 'Auto, HDR screen, Dolby Vision' 'screen' $dovi 'hdr' $false
    Expect-ScreenPlayback 'Auto, an unexpected report, HDR10' 'screen' $hdr10 'unexpected' $false
    Expect-Playback 'Auto, no report, HDR10' 'screen' $hdr10 (Web-Profile) $false
    Expect-ScreenPlayback 'HDR on, SDR screen, HDR10' 'on' $hdr10 'sdr' $false
    Expect-ScreenPlayback 'HDR off, HDR screen, HDR10' 'off' $hdr10 'hdr' $true

    '--- Web client page'
    $marker = 'X-Extended-Screen'
    $control = Get-Raw '/web/main.jellyfin.bundle.js' @{ 'Accept-Encoding' = 'gzip' }
    Pass-Fail 'The server does compress when asked' ($control.Encoding -eq 'gzip') "encoding=$($control.Encoding)"
    foreach ($path in '/web/', '/web/index.html') {
        foreach ($encoding in $null, 'gzip', 'br', 'gzip, deflate, br') {
            $page = Get-Raw $path $(if ($encoding) { @{ 'Accept-Encoding' = $encoding } } else { @{} })
            Pass-Fail "$path with encoding '$encoding' has the script" (($page.Status -eq 200) -and $page.Text.Contains($marker)) "status=$($page.Status) encoding=$($page.Encoding)"
            Pass-Fail "$path with encoding '$encoding' is compressed only if it can be" ($page.Encoding -eq $(if ($encoding -match 'gzip') { 'gzip' } else { '' })) "encoding=$($page.Encoding) length=$($page.Length)"
        }
    }

    $page = Get-Raw '/web/' @{ 'If-Modified-Since' = [DateTime]::UtcNow.AddYears(1).ToString('R') }
    Pass-Fail 'A cached copy is replaced, not reused' (($page.Status -eq 200) -and $page.Text.Contains($marker)) "status=$($page.Status)"
    Pass-Fail 'The page is otherwise intact' ($page.Text -match '(?s)main\.jellyfin\.bundle\.js.*</script></head><body.*</html>') ''

    '--- Playback settings toggle'
    # A browser isn't available here, so this checks what the toggle relies on: the rest needs a look in a browser.
    Pass-Fail 'The page has the toggle' ($page.Text.Contains('extendedHdrSection')) ''
    foreach ($needed in 'mypreferencesplayback', 'qualitySections') {
        $files = docker exec $container sh -c "grep -l $needed /jellyfin/jellyfin-web/*.js"
        Pass-Fail "The web client still has $needed" ([bool]$files) ''
    }

    '--- Admin page'
    $pageInfo = Call GET '/web/ConfigurationPages' $admin $null | ForEach-Object { $_ } | Where-Object Name -eq 'Jellyfin Extended'
    Pass-Fail 'The page is listed for the plugin' (($pageInfo.PluginId -replace '-') -eq '6f0c2b7e4d1a4c869a532e7b8d1f3c40') $pageInfo.PluginId
    $pageHtml = (Invoke-WebRequest "$base/web/ConfigurationPage?name=Jellyfin%20Extended" -SkipHttpErrorCheck).Content
    Pass-Fail 'The page is served' ($pageHtml -match 'extendedDevicesPage') ''

    function Admin-Devices { Call GET '/Extended/Hdr/Devices' $admin $null | ForEach-Object { $_ } }
    function Admin-Mode($device) { (Admin-Devices | Where-Object Id -ceq $device).Mode }
    function Admin-Set($device, $mode) { Call POST "/Extended/Hdr/Devices?deviceId=$([Uri]::EscapeDataString($device))&mode=$mode" $admin $null | Out-Null }

    Login 'phone' | Out-Null
    $known = @((Call GET '/Devices' $admin $null).Items.Id | Sort-Object -Unique)
    $listed = @(Admin-Devices).Id | Sort-Object
    Pass-Fail 'Every device known to the server is listed' (($known -join ',') -ceq ($listed -join ',')) "server=$($known.Count) listed=$($listed.Count)"
    Pass-Fail 'A device with no setting shows as Auto' ((Admin-Mode 'phone') -eq 'Auto') (Admin-Mode 'phone')
    Pass-Fail "A device's own setting shows" ((Admin-Mode 'victim') -eq 'Off') (Admin-Mode 'victim')
    $rawList = (Invoke-WebRequest "$base/Extended/Hdr/Devices" -Headers $admin).Content
    Pass-Fail 'The list has no access tokens' ($rawList -notmatch 'Token') ''

    Admin-Set 'phone' 'Off'
    Pass-Fail 'HDR off from the admin page is saved' ((Admin-Mode 'phone') -eq 'Off') (Admin-Mode 'phone')
    Pass-Fail 'The device sees the same setting' ((Get-Mode 'phone') -eq 'Off') (Get-Mode 'phone')
    Expect-Playback 'Set by an admin, app profile: transcodes' 'phone' $hdr10 (App-Profile) $true
    Expect-Playback 'Set by an admin, web profile: transcodes' 'phone' $hdr10 (Web-Profile) $true
    Expect-Playback 'Set by an admin: other devices not affected' 'other' $hdr10 (App-Profile) $false
    Admin-Set 'phone' 'On'
    Pass-Fail 'HDR on from the admin page is saved' ((Admin-Mode 'phone') -eq 'On') (Admin-Mode 'phone')
    Expect-Playback 'Set to HDR on by an admin: direct play' 'phone' $hdr10 (App-Profile) $false
    Admin-Set 'phone' 'Auto'
    Pass-Fail 'Auto from the admin page is saved' ((Admin-Mode 'phone') -eq 'Auto') (Admin-Mode 'phone')
    Expect-Playback 'Set to Auto by an admin: direct play' 'phone' $hdr10 (App-Profile) $false
    Pass-Fail 'Auto clears the saved entry' ((Get-Content (Join-Path $work 'config/plugins/configurations/Jellyfin.Plugin.Extended.xml') -Raw) -notmatch '<DeviceId>phone</DeviceId>') ''

    Login 'odd & device' | Out-Null
    Admin-Set 'odd & device' 'Off'
    Pass-Fail 'A device ID with special characters works' ((Admin-Mode 'odd & device') -eq 'Off') (Admin-Mode 'odd & device')

    '--- Admin page, bad requests'
    $status = Get-StatusCode POST '/Extended/Hdr/Devices?deviceId=made-up&mode=Off' $admin
    Pass-Fail 'An unknown device is refused' ($status -eq 404) "status=$status"
    Pass-Fail 'An unknown device is not stored' ((Get-Content (Join-Path $work 'config/plugins/configurations/Jellyfin.Plugin.Extended.xml') -Raw) -notmatch 'made-up') ''
    $status = Get-StatusCode POST '/Extended/Hdr/Devices?mode=Off' $admin
    Pass-Fail 'No device ID is refused' ($status -eq 400) "status=$status"
    $status = Get-StatusCode POST '/Extended/Hdr/Devices?deviceId=phone' $admin
    Pass-Fail 'No mode is refused' ($status -eq 400) "status=$status"
    foreach ($badMode in 'Sometimes', '7') {
        $status = Get-StatusCode POST "/Extended/Hdr/Devices?deviceId=phone&mode=$badMode" $admin
        Pass-Fail "The mode $badMode is refused" ($status -eq 400) "status=$status"
    }

    '--- Admin page, non-admin'
    $limitedPassword = [guid]::NewGuid().ToString('N')
    Call POST '/Users/New' $admin @{ Name = 'limited'; Password = $limitedPassword } | Out-Null
    function Login-Limited($device) { (Call POST '/Users/AuthenticateByName' (Auth $device) @{ Username = 'limited'; Pw = $limitedPassword }).AccessToken }
    $limited = Auth 'limited-device' (Login-Limited 'limited-device')
    $status = Get-StatusCode GET '/Extended/Hdr/Devices' $limited
    Pass-Fail 'A non-admin cannot list devices' ($status -eq 403) "status=$status"
    $status = Get-StatusCode POST '/Extended/Hdr/Devices?deviceId=phone&mode=Off' $limited
    Pass-Fail 'A non-admin cannot change another device' ($status -eq 403) "status=$status"
    Pass-Fail "The other device's setting is unchanged" ((Admin-Mode 'phone') -eq 'Auto') (Admin-Mode 'phone')
    $status = Get-StatusCode POST '/Extended/Hdr/Device?mode=Off' $limited
    Pass-Fail 'A non-admin can still change its own device' ($status -eq 204) "status=$status"
    $limitedMode = (Call GET '/Extended/Hdr/Device' $limited $null).Mode
    Pass-Fail 'A non-admin can read its own device' ($limitedMode -eq 'Off') $limitedMode
    Pass-Fail 'Listing signed out is refused' ((Get-StatusCode GET '/Extended/Hdr/Devices') -eq 401) (Get-StatusCode GET '/Extended/Hdr/Devices')
    Pass-Fail 'Changing signed out is refused' ((Get-StatusCode POST '/Extended/Hdr/Devices?deviceId=phone&mode=Off') -eq 401) (Get-StatusCode POST '/Extended/Hdr/Devices?deviceId=phone&mode=Off')

    '--- Admin page, shared device'
    Login 'shared' | Out-Null
    Login-Limited 'shared' | Out-Null
    $shared = @(Admin-Devices | Where-Object Id -ceq 'shared')
    Pass-Fail 'A device with two users is listed once' ($shared.Count -eq 1) "rows=$($shared.Count)"
    Pass-Fail 'It shows the latest user' ($shared[0].LastUserName -eq 'limited') $shared[0].LastUserName

    '--- One-click sign-in'
    function Set-OneClick($value) { Call POST "/Extended/Settings?oneClickSignIn=$value" $admin $null | Out-Null }
    function Get-OneClick { (Call GET '/Extended/Settings' $admin $null).OneClickSignIn }
    # New users start hidden, so show the ones the login page should list.
    function Add-User($name, $userPassword, $changes) {
        $body = @{ Name = $name }
        if ($userPassword) { $body.Password = $userPassword }
        $created = Call POST '/Users/New' $admin $body
        $created.Policy.IsHidden = $false
        foreach ($change in $changes.Keys) { $created.Policy.$change = $changes[$change] }
        Call POST "/Users/$($created.Id)/Policy" $admin $created.Policy | Out-Null
    }
    function Marked($text) { (($text | ConvertFrom-Json) | Where-Object { -not $_.HasPassword }).Name -join ',' }

    Add-User 'open' $null @{}
    Add-User 'locked' ([guid]::NewGuid().ToString('N')) @{}
    Add-User 'openadmin' $null @{ IsAdministrator = $true }
    Add-User 'openhidden' $null @{ IsHidden = $true }
    Add-User 'opendisabled' $null @{ IsDisabled = $true }

    Pass-Fail 'It is off by default' ((Get-OneClick) -eq $false) (Get-OneClick)
    $off = Get-Raw '/Users/Public' @{}
    Pass-Fail 'Off: the login page lists the visible users' ((($off.Text | ConvertFrom-Json).Name -join ',') -eq 'locked,open,openadmin') (($off.Text | ConvertFrom-Json).Name -join ',')
    Pass-Fail 'Off: nobody is marked' (-not (Marked $off.Text)) (Marked $off.Text)
    Pass-Fail 'Off: the server still compresses' ((Get-Raw '/Users/Public' @{ 'Accept-Encoding' = 'gzip' }).Encoding -eq 'gzip') ''
    Set-OneClick 'true'
    $on = Get-Raw '/Users/Public' @{}
    Pass-Fail 'On, with no restart: only the open profile is marked' ((Marked $on.Text) -eq 'open') (Marked $on.Text)
    function With-Mark($text) {
        $openId = ($text | ConvertFrom-Json | Where-Object Name -eq 'open').Id
        [regex]::Replace($text, "(`"Id`":`"$openId`".*?`"HasPassword`":)true", '${1}false')
    }
    Pass-Fail 'On: the rest of the response is unchanged' (($on.Text -ceq (With-Mark $off.Text)) -and ($on.Text -cne $off.Text)) ''
    foreach ($encoding in 'gzip', 'br', 'gzip, deflate, br') {
        $compressed = Get-Raw '/Users/Public' @{ 'Accept-Encoding' = $encoding }
        Pass-Fail "On: works with encoding '$encoding'" (($compressed.Text -ceq $on.Text) -and ($compressed.Length -eq [Text.Encoding]::UTF8.GetByteCount($on.Text))) "length=$($compressed.Length)"
    }
    $status = Get-StatusCode POST '/Users/AuthenticateByName' (Auth 'open-device') '{"Username":"open","Pw":""}'
    Pass-Fail 'The open profile signs in with an empty password' ($status -eq 200) "status=$status"
    $status = Get-StatusCode POST '/Users/AuthenticateByName' (Auth 'open-device') '{"Username":"locked","Pw":""}'
    Pass-Fail 'A profile with a password does not' ($status -eq 401) "status=$status"
    $files = docker exec $container sh -c "grep -l data-haspw /jellyfin/jellyfin-web/*.js"
    Pass-Fail 'The web client still reads the mark' ([bool]$files) ''
    Pass-Fail 'Device settings are kept' ((Get-Mode 'victim') -eq 'Off') (Get-Mode 'victim')
    foreach ($caller in @(@{ Name = 'A non-admin'; Headers = $limited; Status = 403 }, @{ Name = 'Signed out'; Headers = $null; Status = 401 })) {
        $status = Get-StatusCode GET '/Extended/Settings' $caller.Headers
        Pass-Fail "$($caller.Name) cannot read the settings" ($status -eq $caller.Status) "status=$status"
        $status = Get-StatusCode POST '/Extended/Settings?oneClickSignIn=false' $caller.Headers
        Pass-Fail "$($caller.Name) cannot change the settings" (($status -eq $caller.Status) -and (Get-OneClick)) "status=$status"
    }
    $status = Get-StatusCode POST '/Extended/Settings' $admin
    Pass-Fail 'No value is refused' (($status -eq 400) -and (Get-OneClick)) "status=$status"

    '--- Hide Forgot Password'
    function Hides-Forgot { (Get-Raw '/web/' @{}).Text.Contains('btnForgotPassword') }
    Pass-Fail 'It is off by default' (-not (Hides-Forgot)) ''
    Call POST '/Extended/Settings?hideForgotPassword=true' $admin $null | Out-Null
    Pass-Fail 'On, with no restart: the page hides the button' (Hides-Forgot) ''
    Pass-Fail 'One-click sign-in is kept' (Get-OneClick) (Get-OneClick)
    # A browser isn't available here, so this checks the names the style relies on.
    foreach ($needed in 'btnForgotPassword', 'visualLoginForm', 'readOnlyContent') {
        $files = docker exec $container sh -c "grep -l $needed /jellyfin/jellyfin-web/*.js"
        Pass-Fail "The web client still has $needed" ([bool]$files) ''
    }

    '--- Hide library parts'
    # The theme names the same parts, so this runs before one is picked.
    foreach ($part in @(@{ Name = 'view button'; Setting = 'hideLibraryViewButton'; Text = 'library-view-menu' }, @{ Name = 'item count'; Setting = 'hideLibraryItemCount'; Text = 'MuiChip-root' },
            @{ Name = 'Play All and Shuffle'; Setting = 'hideLibraryPlayButtons'; Text = 'ShuffleIcon' }, @{ Name = 'play button on cards'; Setting = 'hideCardPlayButton'; Text = 'cardOverlayFab-primary' },
            @{ Name = 'watched and favourite buttons on cards'; Setting = 'hideCardStateButtons'; Text = '[data-action="none"]' }, @{ Name = 'menu button on cards'; Setting = 'hideCardMenuButton'; Text = '[data-action="menu"]' }, @{ Name = "buttons on people's cards"; Setting = 'hidePersonCardButtons'; Text = '.personCard' }, @{ Name = 'buttons on cards on phones'; Setting = 'hidePhoneCardButtons'; Text = '.card.card' },
            @{ Name = 'poster on item pages'; Setting = 'hideDetailPoster'; Text = '.detailImageContainer' }, @{ Name = 'title on item pages'; Setting = 'hideDetailTitle'; Text = '.itemName' })) {
        Pass-Fail "The $($part.Name) shows by default" (-not (Get-Raw '/web/' @{}).Text.Contains($part.Text)) ''
        Call POST "/Extended/Settings?$($part.Setting)=true" $admin $null | Out-Null
        Pass-Fail "On, with no restart: the page hides the $($part.Name)" ((Get-Raw '/web/' @{}).Text.Contains($part.Text)) ''
    }
    $styles = [regex]::Matches((Get-Raw '/web/' @{}).Text, '<link href="([^"]+\.css[^"]*)"') | ForEach-Object { (Get-Raw "/web/$($_.Groups[1].Value)" @{ 'Accept-Encoding' = 'br' }).Type }
    Pass-Fail 'The page''s stylesheets say they are UTF-8' ($styles.Count -and -not ($styles -ne 'text/css; charset=utf-8')) ($styles -join ', ')
    Pass-Fail 'Ratings have no colours by default' (-not (Get-Raw '/web/' @{}).Text.Contains('data-extended-rating')) ''
    Call POST '/Extended/Settings?colorRatings=true' $admin $null | Out-Null
    Pass-Fail 'On, with no restart: the page colours ratings' ((Get-Raw '/web/' @{}).Text.Contains('data-extended-rating')) ''
    Pass-Fail 'Audio names are full by default' (-not (Get-Raw '/web/' @{}).Text.Contains("'.selectAudio'")) ''
    Call POST '/Extended/Settings?simpleAudioNames=true' $admin $null | Out-Null
    Pass-Fail 'On, with no restart: the page shortens audio names' ((Get-Raw '/web/' @{}).Text.Contains("'.selectAudio'")) ''
    Call POST '/Extended/Settings?simpleAudioNames=false' $admin $null | Out-Null
    Pass-Fail 'Subtitle names are full by default' (-not (Get-Raw '/web/' @{}).Text.Contains('data-extended-name')) ''
    Call POST '/Extended/Settings?simpleSubtitleNames=true' $admin $null | Out-Null
    Pass-Fail 'On, with no restart: the page shortens subtitle names' ((Get-Raw '/web/' @{}).Text.Contains('data-extended-name')) ''
    Call POST '/Extended/Settings?simpleAudioNames=true' $admin $null | Out-Null
    Pass-Fail 'With both on, the page shortens audio and subtitle names' ((Get-Raw '/web/' @{}).Text.Contains("'.selectAudio, .selectSubtitles'")) ''
    Pass-Fail 'The video quality is text by default' (-not (Get-Raw '/web/' @{}).Text.Contains('data-extended-quality')) ''
    Call POST '/Extended/Settings?qualityBadges=true' $admin $null | Out-Null
    Pass-Fail 'On, with no restart: the page shows the video quality as badges' ((Get-Raw '/web/' @{}).Text.Contains('data-extended-quality')) ''
    Pass-Fail 'The credits and tags are open by default' (-not (Get-Raw '/web/' @{}).Text.Contains('extendedMore')) ''
    Call POST '/Extended/Settings?collapseDetails=true' $admin $null | Out-Null
    Pass-Fail 'On, with no restart: the page collapses the credits and tags' ((Get-Raw '/web/' @{}).Text.Contains('extendedMore')) ''
    Pass-Fail 'Menus open over their button by default' (-not (Get-Raw '/web/' @{}).Text.Contains('data-extended-placed')) ''
    Call POST '/Extended/Settings?menusUnderButtons=true' $admin $null | Out-Null
    Pass-Fail 'On, with no restart: the page opens menus under their button' ((Get-Raw '/web/' @{}).Text.Contains('data-extended-placed')) ''
    $files = docker exec $container sh -c "grep -l library-view-menu /jellyfin/jellyfin-web/*.js"
    Pass-Fail 'The web client still has library-view-menu' ([bool]$files) ''
    foreach ($needed in 'detailImageContainer', 'detailLogo', 'nameContainer', 'starRatingContainer', 'mediaInfoCriticRating', 'selectAudio', 'selectSubtitles', 'selectSource', 'selectVideo', 'itemDetailsGroup', 'detailsGroupItem', 'itemTags', 'trackSelections', 'actionsheet-not-fullscreen') {
        $files = docker exec $container sh -c "grep -l $needed /jellyfin/jellyfin-web/*.js /jellyfin/jellyfin-web/*.html"
        Pass-Fail "The web client still has $needed" ([bool]$files) ''
    }

    # The theme cuts the critics' icons out of these files.
    foreach ($icon in 'fresh', 'rotten') {
        $status = Get-StatusCode GET "/web/assets/img/$icon.svg"
        Pass-Fail "The web client still has $icon.svg" ($status -eq 200) "status=$status"
    }

    '--- Theme'
    function Has-Theme { (Get-Raw '/web/' @{}).Text -match '<body[^>]*><style>/\* Cinematic dark' }
    Pass-Fail 'There is none by default' (-not (Has-Theme)) ''
    Call POST '/Extended/Settings?theme=CinematicDark' $admin $null | Out-Null
    Pass-Fail 'Cinematic dark, with no restart: the page has it' (Has-Theme) ''
    Pass-Fail 'The admin page gets its name' ((Call GET '/Extended/Settings' $admin $null).Theme -eq 'CinematicDark') ''
    $status = Get-StatusCode POST '/Extended/Settings?theme=Unknown' $admin
    Pass-Fail 'An unknown theme is refused' (($status -eq 400) -and (Has-Theme)) "status=$status"
    Pass-Fail 'Hiding Forgot Password is kept' (Hides-Forgot) ''

    Admin-Set 'phone' 'Off'

    '--- Restart'
    docker restart $container | Out-Null
    Wait-Server
    Pass-Fail 'A setting from the admin page survives a restart' ((Admin-Mode 'phone') -eq 'Off') (Admin-Mode 'phone')
    Expect-Playback 'Set by an admin: still transcodes after a restart' 'phone' $hdr10 (App-Profile) $true
    Pass-Fail 'HDR off survives a restart' ((Get-Mode 'off') -eq 'Off') (Get-Mode 'off')
    Expect-Playback 'HDR off still transcodes after a restart' 'off' $hdr10 (Web-Profile) $true

    Pass-Fail 'Hiding Forgot Password survives a restart' (Hides-Forgot) ''
    Pass-Fail 'The theme choice survives a restart' (Has-Theme) ''
    $saved = Call GET '/Extended/Settings' $admin $null
    Pass-Fail 'The settings for parts of pages survive a restart' ($saved.HideLibraryViewButton -and $saved.HideLibraryItemCount -and $saved.HideLibraryPlayButtons -and $saved.HideCardPlayButton -and $saved.HideCardStateButtons -and $saved.HideCardMenuButton -and $saved.HidePersonCardButtons -and $saved.HidePhoneCardButtons -and $saved.HideDetailPoster -and $saved.HideDetailTitle -and $saved.ColorRatings -and $saved.SimpleAudioNames -and $saved.SimpleSubtitleNames -and $saved.QualityBadges -and $saved.CollapseDetails -and $saved.MenusUnderButtons) ''
    Call POST '/Extended/Settings?theme=None' $admin $null | Out-Null
    Pass-Fail 'None, with no restart: the theme is gone' (-not (Has-Theme)) ''
    Pass-Fail 'One-click sign-in survives a restart' ((Marked (Get-Raw '/Users/Public' @{}).Text) -eq 'open') (Get-OneClick)
    $on = Get-Raw '/Users/Public' @{}
    Set-OneClick 'false'
    $off = Get-Raw '/Users/Public' @{}
    Pass-Fail 'Turned off again: nobody is marked' (-not (Marked $off.Text)) (Marked $off.Text)
    Pass-Fail 'Turned off again: the rest is unchanged' ($on.Text -ceq (With-Mark $off.Text)) ''

    '--- Back to Auto'
    Set-Mode 'off' 'Auto'
    Pass-Fail 'The device is back on Auto' ((Get-Mode 'off') -eq 'Auto') (Get-Mode 'off')
    Expect-Playback 'Back on Auto: direct play' 'off' $hdr10 (Web-Profile) $false
    $saved = Get-Content (Join-Path $work 'config/plugins/configurations/Jellyfin.Plugin.Extended.xml') -Raw
    Pass-Fail 'The saved entry is cleared' ($saved -notmatch '<DeviceId>off</DeviceId>') ''

    '--- Base URL'
    Set-OneClick 'true'
    $network = Call GET '/System/Configuration/network' $admin $null
    $network.BaseUrl = '/jellyfin'
    Call POST '/System/Configuration/network' $admin $network | Out-Null
    docker restart $container | Out-Null
    $base = "$base/jellyfin"
    Wait-Server
    $marked = Marked (Get-Raw '/Users/Public' @{ 'Accept-Encoding' = 'gzip' }).Text
    Pass-Fail 'One-click sign-in works with a base URL' ($marked -eq 'open') $marked
}
finally {
    docker stop $container 2>$null | Out-Null
}

"FAILURES: $script:failures"
if ($script:failures) { exit 1 }
