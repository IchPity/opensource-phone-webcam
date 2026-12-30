# Downloads ffmpeg, which stands for any other program that uses the camera, and makes it available to the next steps.
$release = 'https://github.com/BtbN/FFmpeg-Builds/releases/download/autobuild-2026-11-30-12-45'
$name, $hash = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') {
    'ffmpeg-n9.1-7-gb19b76de55-winarm64-lgpl-9.1', '9567d114632dff266a5a28af73f2a75aed3f363543f40c67b3286c37c436deb3'
} else {
    'ffmpeg-n9.1-7-gb19b76de55-win64-lgpl-9.1', 'b6542fbb6d391bab3c52f77210e2403b3804b90241c3099f8497d8f4ca772536'
}
$folder = "$env:RUNNER_TEMP\ffmpeg"
curl.exe -sSfL --retry 3 -o "$folder.zip" "$release/$name.zip"
if ((Get-FileHash "$folder.zip").Hash -ne $hash) { throw 'This is not the expected version of ffmpeg.' }
Expand-Archive "$folder.zip" $folder
"$folder\$name\bin" >> $env:GITHUB_PATH
