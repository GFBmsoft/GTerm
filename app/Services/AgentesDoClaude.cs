using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GTerm.Services;

public enum EstadoDoAgente
{
    Rodando,
    Concluido,
    /// <summary>Foi interrompido, o Claude da conversa saiu, ou ele parou de escrever sem dizer que terminou.</summary>
    Parado,
}

/// <summary>Um subagente de uma conversa do Claude.</summary>
/// <param name="Tipo">O agentType ("Explore", "Plan", "auditor"…); no fork de uma skill, o nome dela ("/code-review").</param>
/// <param name="Skill">É o fork de uma skill, não um agente chamado pela ferramenta Agent.</param>
/// <param name="Proprio">Agente do usuário (~\.claude\agents), não um dos que vêm com o Claude Code.</param>
/// <param name="Modelo">Sem o "claude-" da frente; vazio quando herda o da conversa.</param>
/// <param name="Profundidade">1 = chamado pela conversa; 2 = por um agente dela, e assim por diante.</param>
/// <param name="Passos">As ferramentas que o agente usou até agora.</param>
/// <param name="Ferramenta">A última delas.</param>
public sealed record Agente(string Id, string Tipo, bool Skill, bool Proprio, string Descricao, string Modelo,
    int Profundidade, DateTime Inicio, DateTime Fim, EstadoDoAgente Estado, int Passos, string Ferramenta);

/// <summary>Os agentes de uma conversa, na ordem em que começaram.</summary>
/// <param name="Anteriores">Os mais antigos que ficaram de fora (<see cref="AgentesDoClaude.Maximo"/>).</param>
public sealed record AgentesDaConversa(IReadOnlyList<Agente> Agentes, int Anteriores);

/// <summary>
/// Os subagentes de uma conversa, pelos arquivos do Claude Code em
/// projects\&lt;chave&gt;\&lt;sessão&gt;\subagents (o formato visto no 2.1.352): o .meta.json diz o tipo, a
/// descrição, o modelo e a profundidade, existe desde o começo e é trocado por outro com
/// <c>finished</c> no fim (ou <c>stoppedByUser</c>, se foi parado); retomado, volta sem nenhum dos dois.
/// O .jsonl cresce a cada passo e é lido só no que foi acrescentado. O agente não diz em que fase
/// da tarefa está: o que dá para mostrar é o tipo, a ordem, o estado, os passos e a última ferramenta.
/// </summary>
public sealed class AgentesDoClaude
{
    /// <summary>Uma conversa retomada dia após dia junta os agentes de todos eles: ficam os mais novos.</summary>
    public const int Maximo = 40;

    // o que o Claude grava no agente interrompido pelo Ctrl+C, com o :" da estrutura: citado num texto, não conta
    private static readonly byte[] Interrupcao = ":\"[Request interrupted by user"u8.ToArray();

    private sealed record Meta(string Tipo, bool Proprio, string Descricao, string Modelo, int Profundidade,
        bool Terminou, bool Parou);

    // um .jsonl: até onde foi lido e o que se sabe dele
    private sealed class Diario
    {
        public long Lido;
        public DateTime? Inicio;
        public int Passos;
        public string Ferramenta = "";
        public bool Interrompido;
    }

    private readonly Dictionary<string, (long Tamanho, DateTime Escrita, Meta Meta)> _metas = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Diario> _diarios = new(StringComparer.OrdinalIgnoreCase);

    // o Claude pode estar trocando um arquivo bem na hora da leitura: fica o que já se sabia
    private readonly Dictionary<string, Agente> _ultimos = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _trava = new();

    /// <summary>A pasta dos agentes da conversa.</summary>
    public static string Pasta(string pastaDaConta, string pasta, string sessao) =>
        Path.Combine(pastaDaConta, "projects", SessoesDoClaude.Chave(pasta), sessao, "subagents");

    /// <param name="pasta">Onde a conversa roda (o cwd dela).</param>
    /// <param name="viva">O Claude da conversa está aberto: sem ele, nenhum agente dela roda.</param>
    public AgentesDaConversa Ler(string pastaDaConta, string pasta, string sessao, bool viva, DateTime agora)
    {
        lock (_trava)
        {
            var dir = Pasta(pastaDaConta, pasta, sessao);
            FileInfo[] arquivos;
            try
            {
                arquivos = Directory.Exists(dir) ? new DirectoryInfo(dir).GetFiles("agent-*") : Array.Empty<FileInfo>();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                arquivos = Array.Empty<FileInfo>();
            }

            var nomes = arquivos.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var agentes = new List<Agente>();
            foreach (var meta in arquivos.Where(f => f.Name.EndsWith(".meta.json", StringComparison.OrdinalIgnoreCase)))
            {
                var nome = meta.Name[..^".meta.json".Length];
                try
                {
                    agentes.Add(_ultimos[meta.FullName] = Agente(meta, nome, nomes.Contains(nome + ".forked-skill.json"), viva, agora));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    if (_ultimos.TryGetValue(meta.FullName, out var ultimo)) agentes.Add(ultimo);
                }
            }

            var ordem = agentes.OrderBy(a => a.Inicio).ToList();
            var fora = Math.Max(0, ordem.Count - Maximo);
            return new AgentesDaConversa(ordem.Skip(fora).ToList(), fora);
        }
    }

    private Agente Agente(FileInfo arquivoDoMeta, string nome, bool skill, bool viva, DateTime agora)
    {
        var meta = LerMeta(arquivoDoMeta);
        var caminho = Path.Combine(arquivoDoMeta.DirectoryName!, nome + ".jsonl");
        var diario = new FileInfo(caminho);

        // o terminado não é mais gravado: lido até o fim, não precisa ser aberto de novo
        var d = _diarios.TryGetValue(caminho, out var lido) ? lido : _diarios[caminho] = new Diario();
        if (diario.Exists && !(meta.Terminou && d.Lido == diario.Length)) Ler(caminho, d);

        // o .jsonl nasce uns milissegundos depois do meta
        var fim = diario.Exists ? diario.LastWriteTime : arquivoDoMeta.LastWriteTime;
        var inicio = d.Inicio ?? (diario.Exists ? diario.CreationTime : arquivoDoMeta.CreationTime);

        var estado = meta.Terminou ? EstadoDoAgente.Concluido
            : meta.Parou || d.Interrompido || !viva || agora - fim > RevisoesDoClaude.Silencio ? EstadoDoAgente.Parado
            : EstadoDoAgente.Rodando;

        // o fork de skill traz o nome dela na descrição ("/code-review")
        var tipo = skill && meta.Descricao.Length > 0 ? meta.Descricao : meta.Tipo;
        var descricao = skill ? "" : meta.Descricao;
        return new Agente(nome["agent-".Length..], tipo, skill, meta.Proprio, descricao, meta.Modelo, meta.Profundidade,
            inicio, fim, estado, d.Passos, d.Ferramenta);
    }

    // o meta é um arquivo novo a cada gravação: a listagem diz quando mudou
    private Meta LerMeta(FileInfo arquivo)
    {
        if (_metas.TryGetValue(arquivo.FullName, out var lido) && lido.Tamanho == arquivo.Length &&
            lido.Escrita == arquivo.LastWriteTimeUtc)
            return lido.Meta;

        var no = JsonNode.Parse(Compartilhado.Texto(arquivo.FullName)) as JsonObject;
        bool Sim(string chave) => Cia.Texto(no?[chave]) == "true";

        var modelo = Cia.Texto(no?["model"]);
        if (modelo == "inherit") modelo = "";
        if (modelo.StartsWith("claude-", StringComparison.Ordinal)) modelo = modelo["claude-".Length..];

        var profundidade = int.TryParse(Cia.Texto(no?["spawnDepth"]), NumberStyles.None, CultureInfo.InvariantCulture, out var p) ? p : 1;
        var meta = new Meta(Cia.Texto(no?["agentType"]) is { Length: > 0 } tipo ? tipo : "agente",
            Cia.Texto(no?["isBuiltIn"]) == "false", Cia.Texto(no?["description"]), modelo, Math.Max(1, profundidade),
            Sim("finished"), Sim("stoppedByUser"));
        _metas[arquivo.FullName] = (arquivo.Length, arquivo.LastWriteTimeUtc, meta);
        return meta;
    }

    // uma linha de tool result com um arquivo embutido passa de megabytes: acima disto é pulada
    private const int MaiorLinha = 64 * 1024 * 1024;

    // o que foi acrescentado desde a última leitura, linha inteira por linha inteira (o laço do ConsumoDoClaude)
    private static void Ler(string caminho, Diario d)
    {
        FileStream fluxo;
        try
        {
            fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                1 << 16, FileOptions.SequentialScan);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return; // apagado entre a listagem e a leitura: vale o que já tinha sido lido
        }

        using (fluxo)
        {
            var fim = fluxo.Length;
            if (fim < d.Lido) // não é mais o mesmo arquivo
            {
                d.Lido = 0;
                d.Inicio = null;
                d.Passos = 0;
                d.Ferramenta = "";
                d.Interrompido = false;
            }
            if (fim == d.Lido) return;

            fluxo.Seek(d.Lido, SeekOrigin.Begin);
            var buffer = new byte[1 << 18];
            var usados = 0;
            var posicao = d.Lido;
            var pulando = false;

            while (posicao < fim)
            {
                if (usados == buffer.Length)
                {
                    if (buffer.Length >= MaiorLinha)
                    {
                        d.Lido += usados;
                        usados = 0;
                        pulando = true;
                    }
                    else
                    {
                        Array.Resize(ref buffer, buffer.Length * 2);
                    }
                }

                var lidos = fluxo.Read(buffer, usados, (int)Math.Min(buffer.Length - usados, fim - posicao));
                if (lidos <= 0) break;
                posicao += lidos;
                usados += lidos;

                var inicio = 0;
                int quebra;
                while ((quebra = Array.IndexOf(buffer, (byte)'\n', inicio, usados - inicio)) >= 0)
                {
                    if (pulando) pulando = false; // o resto da linha gigante
                    else Linha(d, new ReadOnlyMemory<byte>(buffer, inicio, quebra - inicio));
                    inicio = quebra + 1;
                }

                // a linha pela metade vai para o começo e espera o resto
                d.Lido += inicio;
                usados -= inicio;
                if (pulando)
                {
                    d.Lido += usados;
                    usados = 0;
                }
                else if (usados > 0 && inicio > 0)
                {
                    Buffer.BlockCopy(buffer, inicio, buffer, 0, usados);
                }
            }
        }
    }

    private static void Linha(Diario d, ReadOnlyMemory<byte> linha)
    {
        // os registros dos pedidos à API repetem a conversa inteira: nem viram JSON
        var bytes = linha.Span;
        if (bytes.StartsWith("{\"type\":\"api-"u8)) return;

        // aspas sem barra invertida só existem na estrutura da linha, nunca dentro de um texto
        var doAgente = bytes.IndexOf("\"type\":\"assistant\""u8) >= 0;
        var doUsuario = !doAgente && bytes.IndexOf("\"type\":\"user\""u8) >= 0;
        if (!doAgente && !doUsuario) return;

        // qualquer fala depois da interrupção é o agente retomado
        d.Interrompido = doUsuario && bytes.IndexOf(Interrupcao) >= 0;
        var ferramenta = doAgente && bytes.IndexOf("\"type\":\"tool_use\""u8) >= 0;
        if (!ferramenta && (doAgente || d.Inicio is not null)) return;

        try
        {
            using var doc = JsonDocument.Parse(linha);
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("type", out var tipo)) return;

            // o começo é a primeira fala do usuário (o pedido): antes dela vêm linhas copiadas da
            // conversa, com o horário de lá, e o fork começa sem horário nenhum
            if (tipo.ValueEquals("user"u8) && d.Inicio is null &&
                raiz.TryGetProperty("timestamp", out var t) && t.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(t.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var quando))
                d.Inicio = quando.LocalDateTime;

            if (!tipo.ValueEquals("assistant"u8) || !raiz.TryGetProperty("message", out var mensagem) ||
                mensagem.ValueKind != JsonValueKind.Object || !mensagem.TryGetProperty("content", out var conteudo) ||
                conteudo.ValueKind != JsonValueKind.Array)
                return;

            foreach (var parte in conteudo.EnumerateArray())
                if (parte.ValueKind == JsonValueKind.Object && parte.TryGetProperty("type", out var tp) && tp.ValueEquals("tool_use"u8))
                {
                    d.Passos++;
                    if (parte.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String) d.Ferramenta = n.GetString() ?? "";
                }
        }
        catch (JsonException)
        {
            // linha cortada ou torta: as outras contam
        }
    }
}
