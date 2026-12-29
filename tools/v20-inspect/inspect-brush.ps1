$ErrorActionPreference='Stop'
[Reflection.Assembly]::LoadFrom('bin\0Harmony.dll') | Out-Null
$a=[Reflection.Assembly]::LoadFrom('bin\TiaStMonitor.EditorPrototype.V20.Scl.v2.dll')
$t=$a.GetType('TiaStMonitor.V20.ValuePainter')
foreach($f in $t.GetFields([Reflection.BindingFlags]'Public,NonPublic,Static')) {
  if($f.Name -match 'Neutral|Ink|Amber|Green|Center') {
    try { $v=$f.GetValue($null); if($v -is [System.Drawing.SolidBrush]) { $c=$v.Color; $s='ARGB=({0},{1},{2},{3})' -f $c.A,$c.R,$c.G,$c.B } else { $s=[string]$v }; '{0} : {1} : {2}' -f $f.FieldType.Name,$f.Name,$s } catch { '{0} ERR {1}' -f $f.Name,$_.Exception.InnerException.Message }
  }
}
'--- SpanInfo fields ---'
$a.GetType('TiaStMonitor.V20.SpanInfo').GetFields() | ForEach-Object { '{0} {1}' -f $_.FieldType.Name,$_.Name }
'--- CommentDisplay strings on Paint? ---'
$a.GetType('TiaStMonitor.V20.LayoutEngine').GetMethod('Shorten',[Reflection.BindingFlags]'Static,NonPublic,Public').ToString()
'--- CommentReader.Clean probe ---'
$cr=$a.GetType('TiaStMonitor.V20.CommentReader'); $cr.GetMethods([Reflection.BindingFlags]'Static,Public,NonPublic') | ForEach-Object { $_.ToString() }
'--- test Clean strings ---'
$clean=$cr.GetMethod('Clean',[Reflection.BindingFlags]'Static,Public,NonPublic')
foreach($s in @('hello','  hello  ','// hello','(* hi *)','','   ','//','// ','(* *)',"hello`r`nworld")) { try { $r=$clean.Invoke($null,@($s)); 'in=[{0}] => [{1}] len={2}' -f $s,$r,($r.Length) } catch { 'ERR '+$_.Exception.InnerException.Message } }
