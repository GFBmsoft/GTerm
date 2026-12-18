using System;
using System.Globalization;
using System.IO;
using System.Linq;
using GTerm.Services;
using GTerm.ViewModels;
using Xunit;

namespace GTerm.Tests;

/// <summary>
/// Os agentes de uma conversa, lidos dos arquivos que o Claude Code grava em subagents (o formato
/// do 2.1.352): a ordem pelo pedido de cada um, o tipo, os passos, e o estado pelo meta, pela
/// interrupção, pelo Claude aberto e pelo silêncio.
/// </summary>
public class AgentesTests : IDisposable
{
    private const string Pasta = @"D:\Projetos\Private\GTerm";
    private const string Sessao = "conversa";

    private readonly string _raiz = Directory.CreateTempSubdirectory("gterm-agentes-").FullName;
    private readonly DateTime _agora = DateTime.Now;
    private string Conta => Path.Combine(_raiz, ".claude");
    private string Dir => AgentesDoClaude.Pasta(Conta, Pasta, Sessao);

    public AgentesTests() => Directory.CreateDirectory(Dir);

    public void Dispose()
    {
        try { Directory.Delete(_raiz, true); } catch (IOException) { }
    }

    private string Meta(string id, string json)
    {
        var arquivo = Path.Combine(Dir, $"agent-{id}.meta.json");
        File.WriteAllText(arquivo, json);
        return arquivo;
    }

    private string Diario(string id, params string[] linhas)
    {
        var arquivo = Path.Combine(Dir, $"agent-{id}.jsonl");
        File.WriteAllText(arquivo, string.Concat(linhas.Select(l => l + "\n")));
        return arquivo;
    }

    private static string Iso(DateTime quando) =>
        quando.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    private static string Pedido(DateTime quando, string texto = "faça isto") =>
        "{\"parentUuid\":null,\"isSidechain\":true,\"agentId\":\"x\",\"type\":\"user\",\"message\":{\"role\":\"user\",\"content\":\"" +
        texto + "\"},\"uuid\":\"u\",\"timestamp\":\"" + Iso(quando) + "\"}";

    // a linha copiada da conversa-mãe, com o horário de lá
    private static string Copiada(DateTime quando) =>
        "{\"parentUuid\":null,\"isSidechain\":true,\"agentId\":\"x\",\"type\":\"attachment\",\"attachment\":{\"type\":\"queued_command\"," +
        "\"prompt\":\"oi\"},\"renderedRole\":\"user\",\"timestamp\":\"" + Iso(quando) + "\"}";

    private static string Ferramenta(DateTime quando, params string[] nomes) =>
        "{\"parentUuid\":\"p\",\"isSidechain\":true,\"message\":{\"model\":\"claude-opus-5-5\",\"id\":\"m\",\"type\":\"message\"," +
        "\"role\":\"assistant\",\"content\":[" +
        string.Join(",", nomes.Select(n => "{\"type\":\"tool_use\",\"id\":\"t\",\"name\":\"" + n + "\",\"input\":{}}")) +
        "],\"stop_reason\":\"tool_use\"},\"type\":\"assistant\",\"uuid\":\"a\",\"timestamp\":\"" + Iso(quando) + "\"}";

    private static string Fala(DateTime quando) =>
        "{\"parentUuid\":\"p\",\"isSidechain\":true,\"message\":{\"model\":\"claude-opus-5-5\",\"id\":\"m2\",\"type\":\"message\"," +
        "\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":\"pronto\"}]},\"type\":\"assistant\",\"timestamp\":\"" + Iso(quando) + "\"}";

    private static string Interrupcao(DateTime quando) => Pedido(quando, "[Request interrupted by user for tool use]");

    // o registro do pedido à API repete a conversa, com as ferramentas dentro: não conta
    private const string PedidoAApi =
        "{\"type\":\"api-request\",\"body\":{\"messages\":[{\"type\":\"assistant\",\"content\":[{\"type\":\"tool_use\",\"name\":\"Bash\"}]}]}}";

    private AgentesDaConversa Ler(bool viva = true) => new AgentesDoClaude().Ler(Conta, Pasta, Sessao, viva, _agora);

    [Fact]
    public void OrdemTipoModeloEPassos()
    {
        var t0 = _agora.AddMinutes(-30);

        // o Plan terminou: começa no pedido, não na linha copiada de duas horas antes
        Meta("plan", """{"agentType":"Plan","isBuiltIn":true,"description":"Plano Fable: painel","spawnDepth":1,"model":"fable","finished":true}""");
        Diario("plan", Copiada(t0.AddHours(-2)), Pedido(t0), Ferramenta(t0.AddMinutes(1), "Read"), PedidoAApi,
            Ferramenta(t0.AddMinutes(2), "Grep"), Fala(t0.AddMinutes(3)));

        // o Explore começou antes e roda
        Meta("explore", """{"agentType":"Explore","isBuiltIn":true,"description":"Procura o leitor","spawnDepth":1,"model":"claude-opus-5-5"}""");
        var explore = Diario("explore", Pedido(t0.AddMinutes(-10)), Ferramenta(t0.AddMinutes(-9), "Glob", "Read"));

        // o fork do /code-review: começa sem horário nenhum, e o nome vem na descrição
        Meta("revisao", """{"agentType":"general-purpose","isBuiltIn":true,"name":"code-review","description":"/code-review","model":"inherit","finished":true}""");
        File.WriteAllText(Path.Combine(Dir, "agent-revisao.forked-skill.json"), """{"skillName":"code-review"}""");
        Diario("revisao", """{"type":"fork-context-ref","ref":"abc"}""", Pedido(t0.AddMinutes(5)));

        // o auditor acabou de subir: só o meta existe
        Meta("auditor", """{"agentType":"auditor","isBuiltIn":false,"description":"Esteira","spawnDepth":2,"model":"claude-fable-5-2"}""");

        var leitor = new AgentesDoClaude();
        var lidos = leitor.Ler(Conta, Pasta, Sessao, true, _agora);
        Assert.Equal(new[] { "explore", "plan", "revisao", "auditor" }, lidos.Agentes.Select(a => a.Id));
        Assert.Equal(0, lidos.Anteriores);

        var plan = lidos.Agentes[1];
        Assert.Equal(("Plan", "Plano Fable: painel", "fable"), (plan.Tipo, plan.Descricao, plan.Modelo));
        Assert.Equal(t0, plan.Inicio, TimeSpan.FromMilliseconds(1));
        Assert.Equal((EstadoDoAgente.Concluido, 2, "Grep"), (plan.Estado, plan.Passos, plan.Ferramenta));

        var e = lidos.Agentes[0];
        Assert.Equal(("Explore", "opus-5-5", EstadoDoAgente.Rodando, 2, "Read"), (e.Tipo, e.Modelo, e.Estado, e.Passos, e.Ferramenta));

        var revisao = lidos.Agentes[2];
        Assert.Equal(("/code-review", true, "", ""), (revisao.Tipo, revisao.Skill, revisao.Descricao, revisao.Modelo));
        Assert.Equal(t0.AddMinutes(5), revisao.Inicio, TimeSpan.FromMilliseconds(1));

        var auditor = lidos.Agentes[3];
        Assert.Equal((true, 2, EstadoDoAgente.Rodando, 0), (auditor.Proprio, auditor.Profundidade, auditor.Estado, auditor.Passos));

        // a linha pela metade espera o resto; inteira, conta
        File.AppendAllText(explore, Ferramenta(_agora.AddMinutes(-1), "Bash")[..40]);
        Assert.Equal(2, leitor.Ler(Conta, Pasta, Sessao, true, _agora).Agentes[0].Passos);
        File.AppendAllText(explore, Ferramenta(_agora.AddMinutes(-1), "Bash")[40..] + "\n");
        var inteira = leitor.Ler(Conta, Pasta, Sessao, true, _agora).Agentes[0];
        Assert.Equal((3, "Bash"), (inteira.Passos, inteira.Ferramenta));

        // termina entre duas leituras: os passos do fim também contam
        File.AppendAllText(explore, Ferramenta(_agora, "Edit") + "\n");
        Meta("explore", """{"agentType":"Explore","isBuiltIn":true,"description":"Procura o leitor","spawnDepth":1,"model":"claude-opus-5-5","finished":true}""");
        var terminado = leitor.Ler(Conta, Pasta, Sessao, true, _agora).Agentes.Single(a => a.Id == "explore");
        Assert.Equal((EstadoDoAgente.Concluido, 4, "Edit"), (terminado.Estado, terminado.Passos, terminado.Ferramenta));

        // a cor e o glifo de cada tipo, os da mesma ação no resto do app
        Assert.Equal(new[] { "azul", "roxo", "laranja", "amarelo" }, lidos.Agentes.Select(a => AgenteViewModel.Aparencia(a).Cor));
        // o code review pedido com argumentos traz todos na descrição
        Assert.Equal("laranja", AgenteViewModel.Aparencia(revisao with { Tipo = "/code-review high 0614500..ed750d1" }).Cor);
    }

    [Fact]
    public void EstadosDoAgente()
    {
        var t0 = _agora.AddMinutes(-20);
        Meta("parado", """{"agentType":"Plan","description":"parado pelo Ctrl+C","stoppedByUser":true,"sweptByStop":true}""");
        Diario("parado", Pedido(t0));
        Meta("interrompido", """{"agentType":"Explore","description":"interrompido"}""");
        var interrompido = Diario("interrompido", Pedido(t0.AddMinutes(1)), Ferramenta(t0.AddMinutes(2), "Read"), Interrupcao(t0.AddMinutes(3)));
        Meta("calado", """{"agentType":"general-purpose","description":"calado"}""");
        var calado = Diario("calado", Pedido(t0.AddMinutes(2)));
        File.SetLastWriteTime(calado, _agora - RevisoesDoClaude.Silencio - TimeSpan.FromMinutes(1));
        var retomado = Meta("retomado", """{"agentType":"auditor","isBuiltIn":false,"description":"retomado","finished":true}""");
        Diario("retomado", Pedido(t0.AddMinutes(4)));
        // o pedido que só cita o texto da interrupção (o fonte deste projeto o tem) não é uma
        Meta("citado", """{"agentType":"Explore","description":"citado"}""");
        Diario("citado", Pedido(t0.AddMinutes(5), "procure \\\"[Request interrupted by user\\\" e text=[Request interrupted by user for tool use]"));

        var leitor = new AgentesDoClaude();
        EstadoDoAgente Estado(string id, bool viva = true) =>
            leitor.Ler(Conta, Pasta, Sessao, viva, _agora).Agentes.Single(a => a.Id == id).Estado;

        Assert.Equal(EstadoDoAgente.Parado, Estado("parado"));
        Assert.Equal(EstadoDoAgente.Parado, Estado("interrompido"));
        Assert.Equal(EstadoDoAgente.Parado, Estado("calado"));
        Assert.Equal(EstadoDoAgente.Concluido, Estado("retomado"));
        Assert.Equal(EstadoDoAgente.Rodando, Estado("citado"));

        // o agente interrompido volta a falar: foi retomado
        File.AppendAllText(interrompido, Fala(_agora) + "\n");
        Assert.Equal(EstadoDoAgente.Rodando, Estado("interrompido"));

        // sem o Claude da conversa, nenhum agente dela roda
        Assert.Equal(EstadoDoAgente.Parado, Estado("interrompido", viva: false));

        // retomado pelo SendMessage, o meta é regravado sem o finished
        File.WriteAllText(retomado, """{"agentType":"auditor","isBuiltIn":false,"description":"retomado de novo"}""");
        File.SetLastWriteTimeUtc(retomado, DateTime.UtcNow.AddSeconds(5));
        Assert.Equal(EstadoDoAgente.Rodando, Estado("retomado"));

        // o Claude troca o meta bem na hora da leitura: fica o que já se sabia
        File.WriteAllText(retomado, """{"agentType":"auditor","isBuiltIn":false,"description":"retomado","finished":true}""");
        File.SetLastWriteTimeUtc(retomado, DateTime.UtcNow.AddSeconds(10));
        using (new FileStream(retomado, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var lido = leitor.Ler(Conta, Pasta, Sessao, true, _agora).Agentes.Single(a => a.Id == "retomado");
            Assert.Equal(("retomado de novo", EstadoDoAgente.Rodando), (lido.Descricao, lido.Estado));
        }
        Assert.Equal(EstadoDoAgente.Concluido, Estado("retomado"));
    }

    [Fact]
    public void ConversaSemAgentesEConversaLonga()
    {
        Assert.Empty(new AgentesDoClaude().Ler(Conta, Pasta, "outra", true, _agora).Agentes);

        // uma conversa retomada dia após dia: ficam os mais novos, e a conta dos que saíram
        for (var i = 0; i < AgentesDoClaude.Maximo + 2; i++)
        {
            Meta($"a{i:00}", """{"agentType":"Explore","finished":true}""");
            Diario($"a{i:00}", Pedido(_agora.AddHours(-50).AddMinutes(i)));
        }
        var lidos = Ler();
        Assert.Equal(AgentesDoClaude.Maximo, lidos.Agentes.Count);
        Assert.Equal(2, lidos.Anteriores);
        Assert.Equal("a02", lidos.Agentes[0].Id);
    }
}
