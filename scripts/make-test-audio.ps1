# Creates test recordings with the voices built into Windows, for:
#   nova-cli live <folder>
param([string]$Out = (Join-Path $PSScriptRoot "..\test-audio"))

Add-Type -AssemblyName System.Speech
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$format = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,
    [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)

$speaker = New-Object System.Speech.Synthesis.SpeechSynthesizer
$mine = @($speaker.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -like "en-*" })[0].VoiceInfo.Name

function Write-Line([string]$name, [string]$text, [string]$voice) {
    $speaker.SelectVoice($voice)
    $speaker.SetOutputToWaveFile((Join-Path $Out "$name.wav"), $format)
    $speaker.SpeakSsml("<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='en-US'>$text</speak>")
}

Write-Line "messy" "Uh, hey Sam, so, um, the demo is Friday at four P M, no, five P M." $mine
Write-Line "mode" "Nova." $mine
Write-Line "scribe" "Scribe." $mine
Write-Line "tab" "New tab." $mine
Write-Line "scroll" "Scroll down." $mine
Write-Line "type" "Type." $mine
Write-Line "type_move" "Type, can we move the call to three P M?" $mine
Write-Line "mode_tab" "Nova, new tab." $mine
Write-Line "mention" "Please tell me about Nova tomorrow." $mine
Write-Line "start_day" "Start my day." $mine
Write-Line "loud" "It is way too loud in here." $mine
Write-Line "done_window" "I am done with this window." $mine
Write-Line "no" "No." $mine
Write-Line "yes" "Yes." $mine
Write-Line "joke" "Tell me a joke." $mine
Write-Line "keyword" "Gemma, it is way too loud in here." $mine
Write-Line "screen" "On the screen, click plugins." $mine
Write-Line "like" "Gemma, like this post." $mine
Write-Line "keyword_alone" "Gemma." $mine

$speaker.Dispose()
Write-Output "Wrote test recordings to $Out (voice: '$mine')."
