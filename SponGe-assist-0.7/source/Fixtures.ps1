$ErrorActionPreference='Stop'
$dir=Join-Path $PWD 'speech04'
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
foreach($phrase in @("Спонж, как сравнить","два вектора","если порядок не важен","Спонж новая задача","как сравнить два вектора","Спонж","и как это работает","переведи слово очередь")){
 Write-VoiceFixture $voices[0] $phrase 0
 $i++
}
foreach($name in $voices){
 foreach($phrase in @("закрыть","закрыть файл","как закрыть окно","покажи","закрыть","закрыть","открыть","скажи","закрой","закрыть приложение","благодарю","закрыть скобку")){
 $rate=if($i%12 -eq 0){-2}elseif($i%12 -eq 1){3}else{0}
 Write-VoiceFixture $name $phrase $rate
 $i++
 }
}
foreach($name in $voices){
 foreach($phrase in @("вниз","вниз следующая страница","вверх","вверх предыдущая страница","следующая страница","предыдущая страница","вниз","вниз следующая страница","вниз","вниз следующая страница","вниз по лестнице","вверх по списку","как прокрутить вниз","переведи слово вниз","вниз, следующая страница","вниз на страницу")){
 $rate=if($i%16 -in 6,7){-2}elseif($i%16 -in 8,9){3}else{0}
 Write-VoiceFixture $name $phrase $rate
 $i++
 }
}
