# Creates the recordings for: nova-cli practice <folder>
param([string]$Out = (Join-Path $PSScriptRoot "..\test-audio-practice"))

Add-Type -AssemblyName System.Speech
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$format = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,
    [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
$speaker = New-Object System.Speech.Synthesis.SpeechSynthesizer
$voice = @($speaker.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -like "en-*" })[0].VoiceInfo.Name
$speaker.SelectVoice($voice)

function Write-Line([string]$name, [string]$text) {
    $speaker.SetOutputToWaveFile((Join-Path $Out "$name.wav"), $format)
    $speaker.SpeakSsml("<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='en-US'>$text</speak>")
}

Write-Line "mode" "Nova."
Write-Line "scribe" "Scribe."
Write-Line "click_play" "Click Play."
Write-Line "click_done" "Click Done."
Write-Line "scroll" "Scroll down."
Write-Line "open_firefox" "Open Firefox."
Write-Line "close_window" "Close window."
Write-Line "new_tab" "New tab."
Write-Line "type_hello" "Type hello."

$speaker.Dispose()
Write-Output "Wrote practice recordings to $Out (voice: '$voice')."
