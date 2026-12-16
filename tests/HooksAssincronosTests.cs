using System;
using System.IO;
using System.Text.Json.Nodes;
using GTerm.Services;
using Xunit;

namespace GTerm.Tests;

/// <summary>
/// Os "rodando" do UserPromptSubmit e do PostToolUse vão como assíncronos, para o Claude não
/// esperar o hook a cada ferramenta; um aviso atrasado não pode cobrir um mais novo.
/// </summary>
public class HooksAssincronosTests
{
    private static JsonObject Comando(JsonNode json, string evento) =>
        json["hooks"]![evento]![0]!["hooks"]![0]!.AsObject();

    [Fact]
    public void InstalaOsRodandoComoAssincronosECorrigeInstalacaoAntiga()
    {
        var conta = Directory.CreateTempSubdirectory("gterm-conta-").FullName;
        try
        {
            var arquivo = Path.Combine(conta, "settings.json");
            const string exe = @"D:\Apps\GTerm\GTerm.exe";
            ClaudeHooks.Instalar(conta, exe);

            var json = JsonNode.Parse(File.ReadAllText(arquivo))!;
            Assert.True(Comando(json, "PostToolUse")["async"]!.GetValue<bool>());
            Assert.True(Comando(json, "UserPromptSubmit")["async"]!.GetValue<bool>());
            foreach (var evento in new[] { "SessionStart", "PreToolUse", "Notification", "Stop", "SessionEnd" })
                Assert.Null(Comando(json, evento)["async"]);
            Assert.False(ClaudeHooks.Desatualizado(conta, exe));

            // instalada por uma versão anterior: os mesmos comandos, sem o async
            Comando(json, "PostToolUse").Remove("async");
            Comando(json, "UserPromptSubmit").Remove("async");
            File.WriteAllText(arquivo, json.ToJsonString());
            Assert.True(ClaudeHooks.Desatualizado(conta, exe));
            Assert.Equal(new[] { conta }, ClaudeHooks.Corrigir(new[] { conta }, exe));
            json = JsonNode.Parse(File.ReadAllText(arquivo))!;
            Assert.True(Comando(json, "PostToolUse")["async"]!.GetValue<bool>());

            // o Stop assíncrono também é outra instalação: o concluido tem de chegar
            Comando(json, "Stop")["async"] = true;
            File.WriteAllText(arquivo, json.ToJsonString());
            Assert.True(ClaudeHooks.Desatualizado(conta, exe));
        }
        finally
        {
            Directory.Delete(conta, true);
        }
    }

    /// <summary>
    /// O fim só vem quando o Claude sai: o /clear e o /resume também encerram a sessão, e o
    /// processo continua. Instalação de antes, sem o filtro, é refeita.
    /// </summary>
    [Fact]
    public void FimSoQuandoOClaudeSai()
    {
        var conta = Directory.CreateTempSubdirectory("gterm-conta-").FullName;
        try
        {
            var arquivo = Path.Combine(conta, "settings.json");
            const string exe = @"D:\Apps\GTerm\GTerm.exe";
            ClaudeHooks.Instalar(conta, exe);

            var json = JsonNode.Parse(File.ReadAllText(arquivo))!;
            var grupo = json["hooks"]!["SessionEnd"]![0]!.AsObject();
            var filtro = new System.Text.RegularExpressions.Regex(grupo["matcher"]!.GetValue<string>());
            foreach (var motivo in new[] { "logout", "prompt_input_exit", "other" }) Assert.Matches(filtro, motivo);
            foreach (var motivo in new[] { "clear", "resume" }) Assert.DoesNotMatch(filtro, motivo);
            Assert.False(ClaudeHooks.Desatualizado(conta, exe));

            grupo.Remove("matcher");
            File.WriteAllText(arquivo, json.ToJsonString());
            Assert.True(ClaudeHooks.Desatualizado(conta, exe));
            Assert.Equal(new[] { conta }, ClaudeHooks.Corrigir(new[] { conta }, exe));
            Assert.NotNull(JsonNode.Parse(File.ReadAllText(arquivo))!["hooks"]!["SessionEnd"]![0]!["matcher"]);
        }
        finally
        {
            Directory.Delete(conta, true);
        }
    }

    [Theory]
    [InlineData("rodando 100", 200, 1000, true)]     // o do arquivo começou antes
    [InlineData("rodando 200", 200, 1000, true)]     // o mesmo instante
    [InlineData("concluido 300", 200, 1000, false)]  // o do arquivo começou depois: o atrasado perde a vez
    [InlineData("concluido 5000", 200, 1000, true)]  // carimbo do futuro: o relógio voltou
    [InlineData("concluido", 200, 1000, true)]       // sem carimbo
    [InlineData("pronto a", 200, 1000, true)]        // carimbo ilegível
    [InlineData("", 200, 1000, true)]
    public void AvisoAtrasadoNaoCobreOMaisNovo(string noArquivo, long carimbo, long agora, bool grava) =>
        Assert.Equal(grava, ClaudeHooks.PodeGravar(noArquivo, carimbo, agora));

    [Fact]
    public void AvisarGravaComOCarimboDoInicioERespeitaOMaisNovo()
    {
        var arquivo = Path.Combine(Directory.CreateTempSubdirectory("gterm-estado-").FullName, "x.estado");
        var antes = Environment.GetEnvironmentVariable(ClaudeHooks.VarDoArquivo);
        try
        {
            Environment.SetEnvironmentVariable(ClaudeHooks.VarDoArquivo, arquivo);

            // um aviso que começou depois deste processo fica
            var maisNovo = "concluido " + DateTime.UtcNow.Ticks;
            File.WriteAllText(arquivo, maisNovo);
            Assert.True(ClaudeHooks.Avisar(new[] { "--estado", "rodando" }));
            Assert.Equal(maisNovo, File.ReadAllText(arquivo));

            // um mais velho é coberto, com a hora em que este processo começou
            File.WriteAllText(arquivo, "concluido 1");
            Assert.True(ClaudeHooks.Avisar(new[] { "--estado", "rodando" }));
            var gravado = File.ReadAllText(arquivo);
            Assert.Equal("rodando", ClaudeHooks.Evento(gravado));
            Assert.Equal(System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks,
                long.Parse(gravado.Split(' ')[1]));
        }
        finally
        {
            Environment.SetEnvironmentVariable(ClaudeHooks.VarDoArquivo, antes);
            Directory.Delete(Path.GetDirectoryName(arquivo)!, true);
        }
    }
}
