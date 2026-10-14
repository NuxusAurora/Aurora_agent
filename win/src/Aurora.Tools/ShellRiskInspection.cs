using System.Text;
using System.Text.Json;

namespace Aurora.Tools;

internal static class ShellRiskInspection
{
    // Parse the original text as data, never invoke it during inspection. Unknown
    // commands and member calls cannot be proven harmless and need one approval.
    internal static async Task<string> InspectAsync(string directory, string script, CancellationToken cancellation)
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(script));
        var inspection = """
            $text = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('__SCRIPT__'))
            $tokens = $null; $errors = $null
            $ast = [Management.Automation.Language.Parser]::ParseInput($text, [ref]$tokens, [ref]$errors)
            $allowed = @('Get-Content','Get-ChildItem','Get-Item','Get-ItemProperty','Get-Location','Get-Date','Get-Process','Get-Service','Get-Command','Get-Help','Get-FileHash','Test-Path','Join-Path','Split-Path','Resolve-Path','Select-Object','Where-Object','ForEach-Object','Sort-Object','Group-Object','Measure-Object','Compare-Object','Select-String','Format-Table','Format-List','Out-String','Write-Output','Write-Host','Write-Error','Start-Sleep','New-Item','Set-Content','Add-Content','Out-File','Remove-Item','ConvertTo-Json','ConvertFrom-Json','ConvertTo-Csv','ConvertFrom-Csv','Export-Csv','Import-Csv','echo','cat','dir','ls','gc','gci','pwd','select','where','sort','measure','ft','fl','rm','ri','del','erase','rd','rmdir','%','?')
            $unknown = $ast.FindAll({ param($node)
                ($node -is [Management.Automation.Language.CommandAst] -and ($node.GetCommandName() -notin $allowed)) -or
                ($node -is [Management.Automation.Language.InvokeMemberExpressionAst]) -or
                ($node -is [Management.Automation.Language.FunctionDefinitionAst]) -or
                ($node -is [Management.Automation.Language.TypeDefinitionAst]) -or
                ($node -is [Management.Automation.Language.UsingStatementAst])
            }, $true)
            if ($errors.Count -gt 0 -or $unknown.Count -gt 0) { Write-Output 'manual' } else { Write-Output 'transparent' }
            """.Replace("__SCRIPT__", encoded, StringComparison.Ordinal);
        var result = await ShellTool.RunAsync(directory, JsonSerializer.SerializeToElement(new { script = inspection, timeout_seconds = 10 }), cancellation);
        using var json = JsonDocument.Parse(result);
        return json.RootElement.GetProperty("stdout").GetString()?.Trim() == "transparent" ? ""
            : "命令包含未识别程序、函数或方法调用，无法排除重大破坏风险，请核对完整命令。";
    }
}
