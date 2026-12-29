$ErrorActionPreference = 'Stop'
$dir = 'D:\Program Files\Siemens\Automation\Portal V20\bin'
foreach ($n in 'Siemens.Simatic.Lang.PLInternal.dll','Siemens.Simatic.Lang.BlockEditorFrame.dll','Siemens.Simatic.Lang.PLInterface.dll','Siemens.Automation.CommonServices.TextEditor.dll','Siemens.Simatic.Lang.SCLEditor.dll','Siemens.Simatic.PlcLanguages.SCLEditor.dll') {
    try { [Reflection.Assembly]::LoadFrom((Join-Path $dir $n)) | Out-Null } catch { "loadfail $n : $($_.Exception.Message)" }
}
$all = [AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -like 'Siemens.*' }
$iface = $null
foreach ($a in $all) {
    $t = $a.GetType('Siemens.Simatic.PlcLanguages.BlockEditorFrame.Controls.IECPLTextEditor.DebugSupport.ITEDebugValue', $false)
    if ($t) { $iface = $t; break }
}
if (-not $iface) { 'iface NOT FOUND'; exit 1 }
"iface=$($iface.Assembly.FullName)"
foreach ($a in $all) {
    $types = $null
    try { $types = $a.GetTypes() } catch { continue }
    foreach ($t in $types) {
        if (-not $t.IsClass) { continue }
        if (-not $iface.IsAssignableFrom($t)) { continue }
        "TYPE $($t.FullName) base=$($t.BaseType.FullName) asm=$($a.GetName().Name)"
        $t.GetFields([Reflection.BindingFlags]'Instance,Public,NonPublic') | ForEach-Object { "  F $($_.FieldType.FullName) $($_.Name)" }
        $t.GetProperties([Reflection.BindingFlags]'Instance,Public,NonPublic') | ForEach-Object { "  P $($_.PropertyType.FullName) $($_.Name)" }
    }
}
