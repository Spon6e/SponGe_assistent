$ErrorActionPreference='Stop'
$dir=Join-Path $PWD 'speech10'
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
$phrases=@("reverse iterator","move iterator","condition variable","atomic flag","shared mutex","recursive mutex","scoped lock","promise","future","async","thread","dynamic cast","static cast","null pointer","constant expression","no except","template","virtual","override","name space","abstract class","move constructor","copy constructor","pure virtual function","move assignment operator","structured binding","perfect forwarding","rule of five","factory method","visitor pattern","smart pointer","weak pointer","make unique","enable shared from this","dynamic pointer cast","make pair","string view","to string","get line","starts with","ends with","find first of","reverse copy","copy if","find if not","sort","stable sort","partial sort","equal range","next permutation","remove if","transform reduce","count if","partition point","inner product","prime number","max element","min element","set union","set difference","set intersection","ranges sort","views filter","views transform","hash function","reserve","multi map","multi set","forward list","push front","pop front","insert or assign","load factor","max load factor","empty","capacity","resize","iterator","integer sequence","is same","remove reference","time point","steady clock","system clock","file system path","file size","random device","uniform integer distribution","exception pointer","invalid argument","out of range","runtime error","logic error","standard input","standard output","destructor","address of","underlying type","vector","map")
foreach($phrase in $phrases){
 Write-VoiceFixture "Speech\Voices\Tokens\TTS_MS_EN-US_ZIRA_11.0" $phrase 0
 $i++
}
foreach($phrase in @("как работает солнечная батарея","что такое лист бумаги","объясни как работает обычная карта","покажи как работает свет","как работает память человека","сравни два числа","как работает браузер","переведи слово очередь","новая задача переведи слово мама","покажи как работает моя функция","что такое банковская карта","сравни два вектора","покажи как приготовить кофе","объясни что такое время","покажи как работает переводчик","как работает этот код","покажи как работает","покажи как работает в си плюс плюс","объясни метод","покажи пример","что такое","расскажи про","переведи слово","что такое вектор силы")){
 Write-VoiceFixture $voices[0] $phrase 0
 $i++
}
$phrases | Set-Content "$dir\en.txt" -Encoding utf8
