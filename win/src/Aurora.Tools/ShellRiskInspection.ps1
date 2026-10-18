# Embedded trusted inspector. Source is separate Base64 data received over stdin.
$text = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($inspectionPacket.source))
$parsedTokens = $null; $parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseInput($text, [ref]$parsedTokens, [ref]$parseErrors)
if ($parseErrors.Count) { Write-Output 'unknown'; return }

$aliases = @{echo='write-output';cat='get-content';gc='get-content';type='get-content';dir='get-childitem';ls='get-childitem';gci='get-childitem';gi='get-item';gp='get-itemproperty';gps='get-process';gsv='get-service';gcm='get-command';gl='get-location';gu='get-unique';sls='select-string';pwd='get-location';select='select-object';where='where-object';sort='sort-object';measure='measure-object';ft='format-table';fl='format-list';fw='format-wide';fc='format-custom';gm='get-member';gdr='get-psdrive';sc='set-content';ac='add-content';ni='new-item';epcsv='export-csv';ipcsv='import-csv';rm='remove-item';ri='remove-item';del='remove-item';erase='remove-item';rd='remove-item';rmdir='remove-item';'%'='foreach-object';'?'='where-object'}
$allowed = @('get-content','get-childitem','get-item','get-itemproperty','get-itempropertyvalue','get-location','get-date','get-process','get-service','get-command','get-help','get-filehash','get-psdrive','get-psprovider','get-member','get-unique','test-path','join-path','split-path','resolve-path','select-object','where-object','foreach-object','sort-object','group-object','measure-object','compare-object','select-string','format-table','format-list','format-wide','format-custom','format-hex','out-string','out-null','write-output','write-host','write-error','start-sleep','new-item','set-content','add-content','out-file','remove-item','convertto-json','convertfrom-json','convertto-csv','convertfrom-csv','export-csv','import-csv')
$mutations = @('new-item','set-content','add-content','out-file','remove-item','export-csv')

function Static-Values($node) {
    if ($node -is [Management.Automation.Language.StringConstantExpressionAst] -or
        ($node -is [Management.Automation.Language.ExpandableStringExpressionAst] -and $node.NestedExpressions.Count -eq 0)) {
        return @{ known=$true; items=@([string]$node.Value) }
    }
    if ($node -is [Management.Automation.Language.ArrayLiteralAst]) {
        $collected = @()
        foreach ($element in $node.Elements) {
            $part = Static-Values $element
            if (-not $part.known) { return @{known=$false;items=@()} }
            $collected += $part.items
        }
        return @{known=$true;items=$collected}
    }
    return @{known=$false;items=@()}
}

function Command-Arguments($command) {
    $switches = @('force','recurse','nonewline','append','noclobber','confirm','whatif','passthru','verbose','debug','notypeinformation','all','listimported','syntax')
    $valued = @('path','literalpath','filepath','value','encoding','filter','include','exclude','delimiter','width','stream','itemtype','name','target','inputobject','commandtype','erroraction','warningaction','informationaction','errorvariable','warningvariable','informationvariable','outvariable','outbuffer','pipelinevariable')
    $parameterAliases = @{ea='erroraction';wa='warningaction';ev='errorvariable';wv='warningvariable';ov='outvariable';ob='outbuffer';pv='pipelinevariable';vb='verbose';db='debug';wi='whatif';cf='confirm';type='itemtype';lp='literalpath';pspath='literalpath'}
    $named=@{}; $positional=@()
    for ($index=1; $index -lt $command.CommandElements.Count; $index++) {
        $element=$command.CommandElements[$index]
        if ($element -is [Management.Automation.Language.CommandParameterAst]) {
            $parameter=$element.ParameterName.ToLowerInvariant()
            if ($parameterAliases.ContainsKey($parameter)) { $parameter=$parameterAliases[$parameter] }
            $candidates=@(($switches+$valued) | Where-Object { $_.StartsWith($parameter, [StringComparison]::OrdinalIgnoreCase) })
            if (($switches+$valued) -contains $parameter) { $candidates=@($parameter) }
            if ($candidates.Count -ne 1) { return @{known=$false;named=@{};positional=@()} }
            $parameter=$candidates[0]
            if ($switches -contains $parameter) {
                $enabled= -not ($element.Argument -is [Management.Automation.Language.VariableExpressionAst] -and $element.Argument.VariablePath.UserPath -eq 'false')
                $named[$parameter]=@{known=$true;items=@($enabled)}
            } else {
                $argument=$element.Argument
                if ($null -eq $argument) {
                    $index++
                    if ($index -ge $command.CommandElements.Count) { return @{known=$false;named=@{};positional=@()} }
                    $argument=$command.CommandElements[$index]
                }
                $named[$parameter]=Static-Values $argument
            }
        } else { $positional+=,(Static-Values $element) }
    }
    return @{known=$true;named=$named;positional=$positional}
}

function Target-Risk([string]$value) {
    if ([string]::IsNullOrWhiteSpace($value)) { return 'unknown' }
    if ($value -match '(?i)^(?:[^:]+::)?(?:HKLM:|HKCU:|HKEY_|Registry::)' -or $value -match '(?i)PhysicalDrive|^\\\\[.?]\\') { return 'system' }
    if ($value -match '[*?\[\]]' -or $value.StartsWith('\\') -or $value -match '^[^\\/]+::') { return 'unknown' }
    try {
        $full=[IO.Path]::GetFullPath($value)
        $root=[IO.Path]::GetPathRoot($full)
        if ($full.TrimEnd('\') -eq $root.TrimEnd('\') -or [IO.Path]::GetDirectoryName($full) -eq $root) { return 'system' }
        foreach ($critical in @([Environment]::GetFolderPath('Windows'),[Environment]::GetFolderPath('ProgramFiles'),[Environment]::GetFolderPath('ProgramFilesX86'))) {
            if ($critical -and ($full -eq $critical -or $full.StartsWith($critical.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase))) { return 'system' }
        }
        # A link can hide a critical target behind an ordinary visible spelling.
        for ($ancestor=$full; $ancestor; $ancestor=[IO.Path]::GetDirectoryName($ancestor)) {
            try { if (([IO.File]::GetAttributes($ancestor) -band [IO.FileAttributes]::ReparsePoint) -ne 0) { return 'unknown' } }
            catch [IO.FileNotFoundException] {} catch [IO.DirectoryNotFoundException] {}
        }
        return 'transparent'
    } catch { return 'unknown' }
}

function Mutation-Risk($command, [string]$name) {
    $arguments=Command-Arguments $command
    if (-not $arguments.known) { return 'unknown' }
    if ($name -eq 'remove-item' -and $arguments.named.ContainsKey('recurse') -and $arguments.named.recurse.items[0]) { return 'delete' }
    if ($name -eq 'new-item' -and $arguments.named.ContainsKey('itemtype') -and
        (-not $arguments.named.itemtype.known -or @($arguments.named.itemtype.items | Where-Object { $_ -notin @('file','directory') }).Count)) { return 'system' }
    $targets=@()
    foreach ($parameter in @('path','literalpath','filepath')) {
        if ($arguments.named.ContainsKey($parameter)) { $targets+=,$arguments.named[$parameter] }
    }
    if (-not $targets.Count -and $arguments.positional.Count) {
        if ($name -eq 'remove-item') { $targets=$arguments.positional } else { $targets=@($arguments.positional[0]) }
    }
    if (-not $targets.Count -and $name -eq 'new-item' -and $arguments.named.ContainsKey('name')) { $targets=@(@{known=$true;items=@('.')}) }
    if (-not $targets.Count) { return 'unknown' }
    foreach ($target in $targets) {
        if (-not $target.known -or -not $target.items.Count) { return 'unknown' }
        foreach ($value in $target.items) {
            if ($name -eq 'remove-item' -and $value -match '[*?\[\]]') { return 'delete' }
            $destination=$value
            if ($name -eq 'new-item' -and $arguments.named.ContainsKey('name')) {
                if (-not $arguments.named.name.known -or $arguments.named.name.items.Count -ne 1) { return 'unknown' }
                $destination=[IO.Path]::Combine($value,$arguments.named.name.items[0])
            }
            $risk=Target-Risk $destination
            if ($risk -ne 'transparent') { return $risk }
        }
    }
    return 'transparent'
}

function Command-Risk($command) {
    if ($command.InvocationOperator.ToString() -in @('Ampersand','Dot')) { return 'execution' }
    $name=$command.GetCommandName()
    if (-not $name) { return 'unknown' }
    if ($name -match '^(Microsoft\.PowerShell\.(Utility|Management|Core))\\([^\\/:]+)$') { $name=$Matches[3] }
    elseif ($name -match '[\\/]') { return 'execution' }
    $name=$name.ToLowerInvariant()
    if ($aliases.ContainsKey($name)) { $name=$aliases[$name] }
    $nativeName=$name -replace '\.(exe|com)$',''
    if ($nativeName -in @('format','format-volume','diskpart','clear-disk','initialize-disk','remove-partition','bcdedit','bcdboot','bootrec','cipher','vssadmin','wbadmin','manage-bde')) { return 'disk' }
    if ($nativeName -in @('set-mppreference','add-mppreference','stop-service','set-service','reg','netsh','takeown','icacls') -or $name.StartsWith('disable-')) { return 'system' }
    if ($name -in @('iex','invoke-expression','invoke-command','start-process','powershell','pwsh','cmd','wscript','cscript','mshta','rundll32','regsvr32','python','node','bash','wsl') -or $name -match '\.(exe|com|ps1|cmd|bat)$') { return 'execution' }
    if ($name -notin $allowed) { return 'unknown' }
    if ($name -eq 'foreach-object') {
        foreach ($element in @($command.CommandElements | Select-Object -Skip 1)) {
            if ($element -is [Management.Automation.Language.CommandParameterAst]) {
                if (@('process','begin','end') -notcontains $element.ParameterName.ToLowerInvariant() -or
                    ($element.Argument -and $element.Argument -isnot [Management.Automation.Language.ScriptBlockExpressionAst])) { return 'unknown' }
            } elseif ($element -isnot [Management.Automation.Language.ScriptBlockExpressionAst]) { return 'unknown' }
        }
    }
    if ($name -in @('get-command','get-help')) {
        # Dynamic-parameter discovery may invoke provider/function code. Keep
        # these optional forms out of passive metadata lookup.
        foreach ($parameter in @($command.CommandElements | Where-Object { $_ -is [Management.Automation.Language.CommandParameterAst] })) {
            $parameterName=$parameter.ParameterName.ToLowerInvariant()
            if (($name -eq 'get-command' -and ('argumentlist'.StartsWith($parameterName) -or 'args'.StartsWith($parameterName))) -or
                ($name -eq 'get-help' -and 'path'.StartsWith($parameterName))) { return 'unknown' }
        }
        if ($name -eq 'get-command') {
            $metadata=Command-Arguments $command
            if (-not $metadata.known -or $metadata.positional.Count -gt 1 -or
                ($metadata.named.ContainsKey('name') -and $metadata.positional.Count)) { return 'unknown' }
            $names=if ($metadata.named.ContainsKey('name')) { $metadata.named.name } elseif ($metadata.positional.Count) { $metadata.positional[0] } else { @{known=$true;items=@()} }
            if (-not $names.known -or @($names.items | Where-Object { $_ -match '\.ps1$' }).Count) { return 'unknown' }
        }
    }
    if ($name -in $mutations) { return (Mutation-Risk $command $name) }
    return 'transparent'
}

$risks=@()
foreach ($assignment in $ast.FindAll({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst]}, $true)) {
    if ($assignment.Left -isnot [Management.Automation.Language.VariableExpressionAst] -or
        $assignment.Left.VariablePath.UserPath.Contains(':') -or $assignment.Left.VariablePath.UserPath -eq 'PSDefaultParameterValues') { $risks+='unknown' }
}
foreach ($conversion in $ast.FindAll({param($node) $node -is [Management.Automation.Language.ConvertExpressionAst]}, $true)) {
    if ($conversion.Type.TypeName.FullName -in @('scriptblock','System.Management.Automation.ScriptBlock')) { $risks+='execution' }
}
foreach ($update in $ast.FindAll({param($node) $node -is [Management.Automation.Language.UnaryExpressionAst] -and $node.TokenKind.ToString() -match 'PlusPlus|MinusMinus'}, $true)) {
    if ($update.Child -isnot [Management.Automation.Language.VariableExpressionAst] -or $update.Child.VariablePath.UserPath.Contains(':')) { $risks+='unknown' }
}
foreach ($node in $ast.FindAll({param($node) $node -is [Management.Automation.Language.CommandAst] -or $node -is [Management.Automation.Language.FileRedirectionAst] -or $node -is [Management.Automation.Language.InvokeMemberExpressionAst] -or $node -is [Management.Automation.Language.FunctionDefinitionAst] -or $node -is [Management.Automation.Language.TypeDefinitionAst] -or $node -is [Management.Automation.Language.UsingStatementAst]}, $true)) {
    if ($node -is [Management.Automation.Language.CommandAst]) { $risks+=Command-Risk $node }
    elseif ($node -is [Management.Automation.Language.FileRedirectionAst]) {
        $destination=Static-Values $node.Location
        if (-not $destination.known -or $destination.items.Count -ne 1) { $risks+='unknown' }
        else { $risks+=Target-Risk $destination.items[0] }
    } else { $risks+='unknown' }
}
foreach ($kind in @('disk','delete','system','execution','unknown')) {
    if ($risks -contains $kind) { Write-Output $kind; return }
}
Write-Output 'transparent'
