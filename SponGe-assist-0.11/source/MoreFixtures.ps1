$ErrorActionPreference='Stop'
$dir=Join-Path $PWD 'speech11'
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
$phrases=@("remove prefix","remove suffix","resize and overwrite","string find","out pointer","to array","as bytes","notify all","source location","file name","file type directory","file type regular","copy options skip existing","compare exchange loop","future status ready","future status timeout","launch deferred","memory fence","memory ordering","atomic variable","thread creation","thread lifetime","mutex lock","exclusive lock","producer consumer problem","shared state","cache miss","cache line","condition wait","false sharing","static type","dynamic type","object model","base class constructor","default member initializer","class invariant","class declaration","virtual dispatch","diamond inheritance","public inheritance","private inheritance","value category","initialization order","integer overflow","integer division","pointer to array","array of pointers","function parameter pack","global scope","local variable","global variable","block scope","name hiding","overload set","primary template","generic programming","pass by value","pass by reference","default argument","generic function","function call operator","pure function","recursive function","higher order function","callback function","custom allocator","resource management","simple factory","object pool","event loop","state machine","message queue","minimum spanning tree","maximum flow","binary lifting","linear search","interpolation search","tree height","tree depth","leaf node","parent node","child node","min heap","max heap","stable sorting","sorting algorithm","merge two sorted arrays","compile time polymorphism","compiler error","compiler warning","syntax error","static analysis","code coverage","unit testing","test case","test suite","build target","object file","static linking","q string","q object","q thread","q timer","q main window","q push button","q label","q application","q widget","q file","q string list","q text edit","q line edit","add dependencies","find library","find program","target sources","expect equal","assert equal","run all tests","q network access manager")
foreach($phrase in $phrases){
 Write-VoiceFixture "Speech\Voices\Tokens\TTS_MS_EN-US_ZIRA_11.0" $phrase 0
 $i++
}
foreach($phrase in @("как работает этот пример","что такое поток воды","переведи слово окно","как отсортировать два списка","объясни как работает очередь в магазине","что такое адрес дома","покажи как сравнить две строки","пример нового класса","покажи как работает этот метод","что такое память компьютера","найди ошибку в моем коде","покажи как закрыть файл","что такое вектор силы","как работает поле ввода","покажи пример простого цикла","как удалить последний элемент","покажи как работает")){
 Write-VoiceFixture $voices[0] $phrase 0
 $i++
}
$phrases | Set-Content "$dir\en.txt" -Encoding utf8
