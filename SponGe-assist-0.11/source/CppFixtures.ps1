$ErrorActionPreference='Stop'
$dir=Join-Path $PWD 'speech09'
New-Item $dir -ItemType Directory -Force | Out-Null
$i=0
function Write-VoiceFixture($name, $phrase, $rate) {
 $voice=New-Object -ComObject SAPI.SpVoice
 $tok=New-Object -ComObject SAPI.SpObjectToken
 $tok.SetId("HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\$name")
 $voice.Voice=$tok
 $voice.Rate=$rate
 $stream=New-Object -ComObject SAPI.SpFileStream
 $stream.Format.Type=18
 $stream.Open("$dir\$i.wav",3,$false)
 $voice.AudioOutputStream=$stream
 $null=$voice.Speak($phrase)
 $stream.Close()
}
$voices=@("Speech\Voices\Tokens\TTS_MS_RU-RU_IRINA_11.0","Speech_OneCore\Voices\Tokens\MSTTS_V110_ruRU_PavelM")
foreach($name in $voices) {
 foreach($phrase in @("покажи как работает анордеред мэп","покажи как работает анордерд мап","объясни анордеред сэт","как работает пуш бэк","покажи смарт поинтер","что такое шерд пэ тэ эр","как работает лоуэр баунд","покажи как работает вектор","как работает обычная карта","переведи слово мама","покажи как работает","как добавить элемент в","новая задача покажи как работает","расскажи про контейнер","спонж покажи как работает")){
  Write-VoiceFixture $name $phrase 0
  $i++
 }
}
foreach($rate in @(0,-2,2)){
 foreach($phrase in @("unordered map","unordered set","push back","lower bound","shared pointer","priority queue","upper bound","vector","map","unique pointer","make shared","binary search","emplace back","hash map")){
  Write-VoiceFixture "Speech\Voices\Tokens\TTS_MS_EN-US_ZIRA_11.0" $phrase $rate
  $i++
 }
}
