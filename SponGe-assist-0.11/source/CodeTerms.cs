using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

// Only known programming phrases may supply English words. Vosk's Russian
// transcript remains the source of the question and all the surrounding words.
internal static class CodeTerms {
 const RegexOptions Options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
 static readonly Regex Translation=new(@"\b(?:переведи|перевести|перевод|переводится|по английски|по русски|по-английски|по-русски)\b",Options);
 static readonly Regex OtherLanguage=new(@"\b(?:питон\w*|пайтон\w*|python|javascript|джава\w*|ява|java|расте|rust|си шарп|голанг\w*)\b",Options);
 static readonly Regex Technical=new(@"\b(?:работа[ею]т|покажи|пример|такое|объясни|использовать|пользоваться|вызвать|отличается|сравни|разница|реализовать|объявить|создать|добавить|удалить|функци\w*|контейнер\w*|метод\w*|класс\w*|указател\w*|алгоритм\w*|плюс плюс)\b|C\+\+",Options);
 static readonly Regex Keep=new(@"^(?:спонж|новая|задача|покажи|поясни|скажи|расскажи|объясни|найди|ошибку|ошибки|исправь|помоги|почему|коде|моем|моём|контейнер|как|что|работает|такое|пример|использовать|переведи|перевод|закрыть|вниз|вверх|отмена|числа|число|задачу|вектора|слов[оа]|обычная|карта)$",Options);
 static Dictionary<string,string> Phrases=>CppCatalog.Phrases;
 public static string Grammar(Func<string,bool> known)=>JsonSerializer.Serialize(Phrases.Keys
   .Where(p=>p.Split(' ').All(known)).Append("[unk]"));
 static readonly (Regex pattern,string code)[] Spellings={
  (new(Unordered+@"(?:м[аэе][пб]|мапп?|мам|(?:std::)?map)\b",Options),"std::unordered_map"),
  (new(Unordered+@"(?:с[еэ]т|(?:std::)?set)\b",Options),"std::unordered_set"),
  (new(@"\b(?:пуш|push)[ -]*(?:б[еэа]к|бык|back)\b",Options),"push_back"),
  (new(@"\b(?:поп|pop)[ -]*(?:б[еэа]к|back)\b",Options),"pop_back"),
  (new(@"\b(?:[еиэ]мпл[еэ]йс|emplace)[ -]*(?:б[еэа]к|back)\b",Options),"emplace_back"),
  (new(@"\b(?:лоу?л?[еэ]р|lower)[ -]*(?:[бп]аунд|баунти|bound)\b",Options),"std::lower_bound"),
  (new(@"\b(?:апп?[еэ]р|upper)[ -]*(?:баунд|bound)\b",Options),"std::upper_bound"),
  (new(@"\b(?:ш[еэ]р[еэ]?д|shared)[ -]*(?:п[оа]й?инт[еэ]р|по интер|п[иэ] т[иэ] [аэ]р|ptr|pointer)\b",Options),"std::shared_ptr"),
  (new(@"\b(?:юник|unique)[ -]*(?:пойнтер|поинтер|по интер|п[иэ] т[иэ] [аэ]р|ptr|pointer)\b",Options),"std::unique_ptr"),
  (new(@"\b(?:смарт по интер|смарт поинтер)\b",Options),"smart pointer"),
  (new(@"\bприорити кью\b",Options),"std::priority_queue")
 };
 const string Unordered=@"\b(?:[ауоэ]н\s*[оа]рд[еэ]р(?:е|и|э)?[дт]?|[ао]н[ао]р?\s+(?:р\s*[тд]\s*р|ордер[аы]?|ордер[еи]?[дт])|un[- ]?ordered)[ -]*";
 public static bool Bypass(string text)=>Translation.IsMatch(text)||OtherLanguage.IsMatch(text);
 public static string Correct(string text){
  if(Bypass(text))return text;
  text=CppCatalog.Rewrite(text,Technical.IsMatch(text));
  foreach(var entry in Spellings)text=entry.pattern.Replace(text,entry.code);
  if(Technical.IsMatch(text)){
   text=Regex.Replace(text,@"\b(?:она ордер тьма|она жд ма|анар директ мной)\b","std::unordered_map",Options);
   text=Regex.Replace(text,@"\bпо ж (?:бык|бэк|бек)\b","push_back",Options);
   text=Regex.Replace(text,@"\bм[эе]п\b","std::map",Options);
  }
  return text;
 }
 readonly record struct Word(string Text,double Start,double End,double Confidence){
  public double Middle=>(Start+End)/2;
  public static Word[] Read(JsonElement result)=>result.TryGetProperty("result",out var words)?
    words.EnumerateArray().Select(w=>new Word(w.GetProperty("word").GetString()!,w.GetProperty("start").GetDouble(),
      w.GetProperty("end").GetDouble(),w.GetProperty("conf").GetDouble())).ToArray():Array.Empty<Word>();
 }
 // A compact second grammar keeps frequent phrases competitive against
 // thousands of similar sounding terms. It shares the loaded English model.
 const string Common="unordered map|an ordered map|on ordered map|un ordered map|under order map|an order map|on order map|unordered set|an ordered set|on ordered set|un ordered set|under order set|an order set|on order set|priority queue|multi map|multi set|forward list|vector|array|ordered map|map|ordered set|set|list|stack|queue|string|string view|pair|tuple|shared pointer|shared p t r|unique pointer|unique p t r|weak pointer|weak p t r|make unique|make shared|make pair|lower bound|upper bound|binary search|equal range|find if|sort|stable sort|remove if|for each|all of|any of|none of|move|lock guard|unique lock|push back|pop back|push front|pop front|emplace back|in place back|an place back|emplace front|in place front|shrink to fit|insert or assign|hash map|static cast|dynamic cast|constant cast|reinterpret cast|null pointer|smart pointer|template|future";
 public static string Frequent(Func<string,bool> known)=>JsonSerializer.Serialize(Common.Split('|')
    .Concat(new[]{"out pointer","out p t r","in out pointer","in out p t r","resize and overwrite","remove prefix","remove suffix"})
    .Where(p=>Phrases.ContainsKey(p)&&p.Split(' ').All(known)).Append("[unk]"));
 readonly record struct Match(int From,int To,double Start,double End,int Length,string Code,double Score);
 // Each decoder receives the same frames, so compare candidates on one clock.
 public static string Merge(JsonElement russian,JsonElement english,JsonElement core,string original){
  if(Bypass(original))return original;
  var main=Word.Read(english);
  var compact=core.ValueKind==JsonValueKind.Object?Word.Read(core):Array.Empty<Word>();
  var ru=Word.Read(russian);
  bool context=Technical.IsMatch(original);
  bool explicitCode=Regex.IsMatch(original,@"\b(?:код[еау]?|контейнер\w*|функци\w*|метод\w*|алгоритм\w*|стд|кью|си плюс плюс)\b|C\+\+",Options);
  var candidates=new List<Match>();
  bool Agrees(Word[] other,int i,int count,Word[] en){
   for(int k=0;k<count;k++){
    var w=en[i+k];
    if(!other.Any(x=>x.Text==w.Text&&x.Middle>=w.Start&&x.Middle<w.End))return false;
   }
   return true;
  }
  void Scan(Word[] en,bool small){
   for(int i=0;i<en.Length;i++){
    if(en[i].Text=="[unk]")continue;
    int limit=1;
    while(limit<CppCatalog.Longest&&i+limit<en.Length&&en[i+limit].Text!="[unk]")limit++;
    for(int n=limit;n>=1;n--){
     var span=en[i..(i+n)];
     if(!Phrases.TryGetValue(string.Join(" ",span.Select(w=>w.Text)),out var term))continue;
     double begin=span[0].Start,end=span[^1].End;
     var score=span.Average(w=>w.Confidence);
     if(end-begin<(n==1?.24:.36)||span[^1].Confidence<.56||score<(n==1?.89:.62))continue;
     if(n==1&&!context)continue;
     if(span.Zip(span.Skip(1),(x,y)=>y.Start-x.End).Any(g=>g>.22))continue;
     int from=0;
     while(from<ru.Length&&ru[from].Middle<begin)from++;
     int to=from;
     while(to<ru.Length&&ru[to].Middle<end)to++;
     var covered=ru[from..to];
     bool afterPrompt=from>0&&ru[from-1].Text=="работает";
     // Never insert an unrelated short command between two Russian words
     // just because a decoder put it in a gap in the Russian transcript.
     bool corroborated=Agrees(small?main:compact,i,n,en);
#if BENCH
     if(Environment.GetEnvironmentVariable("SPONGE_TRACE")=="2")
      Console.WriteLine($"candidate {term} {score:F2} "+string.Join(" ",covered.Select(w=>$"{w.Text}({w.Confidence:F2})")));
#endif
     // Protect well-recognized Russian prose outside a code question.
     if(!afterPrompt&&!corroborated&&!explicitCode&&covered.Length!=0&&
       (n==1||covered.All(w=>w.Confidence>=.8))&&ru.Length>covered.Length)continue;
     if(n==1&&covered.Length==1&&covered[0].Text=="лист"&&term!="std::list")continue;
     if(n==1&&covered.Length==0&&!corroborated&&!afterPrompt)continue;
     if(covered.Any(w=>Keep.IsMatch(w.Text)&&!(afterPrompt&&n>=2&&w.Text is "как" or "что")))continue;
     if(n==1&&covered.Length!=0&&covered.All(w=>w.Confidence>.91)&&
       !Regex.IsMatch(string.Join(" ",covered.Select(w=>w.Text)),@"^(вектор|мэп|мап|стек|стэк|сэт|сет|кью|стринг|аррей|эррей|лист)$",Options)){
      // An isolated conjunction at the end of a prompt is a weak Russian
      // reading. Prefer a high-confidence common name in this case only.
      bool fragment=small&&score>=.94&&to==ru.Length&&covered.Length==1&&covered[0].Text is "хотя" or "чтобы" or "если";
      if(!afterPrompt||!(corroborated||fragment))continue;
     }
     if(corroborated)score+=.4;
     candidates.Add(new Match(from,to,begin,end,n,term,score));
     break;
    }
   }
  }
  Scan(main,false);Scan(compact,true);
  if(candidates.Count==0)return original;
  var chosen=new List<Match>();
  foreach(var item in candidates.OrderByDescending(c=>c.Length).ThenByDescending(c=>c.Score)){
   if(chosen.Any(c=>c.Start<item.End-.04&&item.Start<c.End-.04||c.From<item.To&&item.From<c.To))continue;
   chosen.Add(item);
  }
  var output=new List<string>();
  int cursor=0;
  foreach(var item in chosen.OrderBy(c=>c.Start)){
   while(cursor<item.From)output.Add(ru[cursor++].Text);
   output.Add(item.Code);cursor=Math.Max(cursor,item.To);
  }
  while(cursor<ru.Length)output.Add(ru[cursor++].Text);
  return string.Join(" ",output);
 }
}
