using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class CppCatalog {
 internal record Entry(string Group,string Code,string[] Forms,string[] Local){
  public string Example=>Forms[0];
  public string Hint=>Local.Length>0?Example+"   ·   "+Local[0]:Example;
  public string Variants=>string.Join("\n",Forms.Concat(Local));
  public string Section {get;}=Group.StartsWith("Qt · ",StringComparison.Ordinal)||Code=="Qt"?"Qt":
    Group.StartsWith("CMake",StringComparison.Ordinal)||Code is "CTest" or "CPack"?"CMake":
    Group.Contains("GoogleTest")?"GoogleTest":
    Group.StartsWith("Алгоритмы",StringComparison.Ordinal)||Group is "Численные алгоритмы" or "Структуры данных"?"Алгоритмы":
    Group is "Многопоточность" or "Конкурентность" or "Атомарные операции" or "Параллелизм" or "Корутины"?"Потоки":"C++";
  public string[] Pronunciations {get;}=Local.Select(Normalize).ToArray();
  public string Index {get;}=Normalize(Code+" "+Group+" "+string.Join(" ",Forms)+" "+string.Join(" ",Local));
 }
 internal static string Normalize(string s)=>Regex.Replace(s.ToLowerInvariant().Replace('ё','е'),@"[_:\s-]+"," ").Trim();
 internal static readonly Dictionary<string,string> Phrases=new(StringComparer.OrdinalIgnoreCase);
 static readonly Dictionary<string,string> Aliases=new(StringComparer.OrdinalIgnoreCase);
 internal static readonly List<Entry> Entries=new();
 internal static readonly int Longest;
 static readonly int MaxWords;
 static IEnumerable<string[]> Rows(string file){
  using var reader=new StreamReader(typeof(CppCatalog).Assembly.GetManifestResourceStream("SponGe."+file)!);
  while(reader.ReadLine() is string line)
   if(line.Trim().Length!=0)yield return line.Split('\t');
 }
 static CppCatalog(){
  var rus=Rows("SpokenAliases").ToDictionary(r=>r[0],r=>r[1].Split('|'));
  var codes=new HashSet<string>();
  foreach(var row in Rows("CppLexicon")){
   var code=row[1];var forms=row[2].Split('|');
   if(!codes.Add(code))throw new InvalidDataException(code);
   foreach(string phrase in forms)Phrases.Add(phrase,code);
   string[] local=rus.Remove(code,out var list)?list:Array.Empty<string>();
   foreach(string phrase in local)Aliases.Add(Normalize(phrase),code);
   if(forms[0].Contains(' '))Aliases.TryAdd(Normalize(forms[0]),code);
   Entries.Add(new Entry(row[0],code,forms,local));
  }
  if(rus.Count!=0)throw new InvalidDataException(string.Join(", ",rus.Keys));
  Longest=Phrases.Keys.Max(s=>s.Count(ch=>ch==' ')+1);
  MaxWords=Aliases.Keys.Max(s=>s.Count(ch=>ch==' ')+1);
 }
 internal static IEnumerable<Entry> Search(string query,string section="Все"){
  var source=section=="Все"?Entries:Entries.Where(e=>e.Section==section||
    section=="C++"&&e.Section is "Алгоритмы" or "Потоки");
  string key=Normalize(query);
  if(key=="")return source;
  var std="std "+key;
  var shortName="::"+query;
  var word=" "+key;
  return source.Where(e=>e.Index.Contains(key,StringComparison.Ordinal))
    .OrderBy(e=>e.Code==query?0:e.Code.Equals(query,StringComparison.OrdinalIgnoreCase)?1:
      e.Pronunciations.Contains(key)||e.Example==key||e.Code.Equals("std"+shortName,StringComparison.OrdinalIgnoreCase)?2:
      e.Index.StartsWith(std,StringComparison.Ordinal)||e.Index.StartsWith(key,StringComparison.Ordinal)?3:
      e.Code.EndsWith(shortName,StringComparison.OrdinalIgnoreCase)?4:e.Index.Contains(word,StringComparison.Ordinal)?5:6)
    .ThenBy(e=>e.Code.Length);
 }
 // Only explicit pronunciations are eligible for text replacement. Never
 // substitute plain English fragments inside identifiers or qualified names.
 static readonly Regex Token=new(@"(?<![\w:])[\p{L}\d]+(?![\w:])");
 internal static string Rewrite(string text,bool technical){
  var words=Token.Matches(text);
  var result=new System.Text.StringBuilder();
  int cursor=0;
  for(int i=0;i<words.Count;i++){
   int begin=words[i].Index;
   for(int n=Math.Min(words.Count-i,MaxWords);n>0;n--){
    var last=words[i+n-1];
    int end=last.Index+last.Length;
    if(end-begin>120)continue;
    string key=Normalize(text[begin..end]);
    if(!Aliases.TryGetValue(key,out var code))continue;
    if(!technical&&n==1&&words.Count>1)continue;
    result.Append(text,cursor,begin-cursor).Append(code);
    cursor=end;i+=n-1;break;
   }
  }
  return cursor==0?text:result.Append(text,cursor,text.Length-cursor).ToString();
 }
}
