using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace GTerm.Services;

/// <summary>Uma pasta de projeto dentro de uma das bases do cia.</summary>
/// <param name="Base">A pasta de onde ele veio (D:\Projetos\DBISAM, D:\Projetos\Private...).</param>
/// <param name="Tipo">delphi, csharp, go, node, python, pwsh ou pasta: decide o ícone.</param>
/// <param name="Subpastas">Pasta sem tipo com subpastas: abre na árvore, como no Explorer.</param>
public sealed record ProjetoDoCia(string Nome, string Pasta, string Base, string Tipo, bool Subpastas = false);

/// <summary>Um projeto aberto pelo cia: entra na lista de recentes.</summary>
/// <param name="Referencia">O caminho do projeto; no formato antigo do estado, só o nome.</param>
public sealed record Recente(string Referencia, DateTime? Quando, string Pedido, string Modo);

public sealed record EstadoDoCia(IReadOnlyList<string> Favoritos, IReadOnlyList<Recente> Recentes)
{
    public static readonly EstadoDoCia Vazio = new(Array.Empty<string>(), Array.Empty<Recente>());
}

/// <summary>A última sessão do Claude com conversa no projeto.</summary>
/// <param name="Contexto">
/// Os tokens que ela relê a cada turno (<see cref="Cia.ContextoDaSessao"/>); null quando não deu
/// para medir, e aí conta como grande.
/// </param>
public sealed record UltimaSessao(string Id, DateTime Quando, long KB, string Titulo, long? Contexto = null);

/// <summary>O git do projeto, como o quadro do dashboard do cia mostra (o Get-GitInfo dele).</summary>
/// <param name="Repositorio">A pasta tem .git.</param>
/// <param name="Erro">O git recusou a pasta: quase sempre o dubious ownership (safe.directory).</param>
/// <param name="Alterados">Arquivos alterados ou novos, como no git status.</param>
/// <param name="Commit">Quando foi o último commit; null num repositório sem commit.</param>
public sealed record InfoDoGit(bool Repositorio, bool Erro, string Branch, int Alterados, int Ahead, int Behind,
    DateTime? Commit, string Mensagem)
{
    public static readonly InfoDoGit SemGit = new(false, false, "", 0, 0, 0, null, "");
    public static readonly InfoDoGit Recusado = SemGit with { Repositorio = true, Erro = true };
}

/// <summary>Como o Claude abre no projeto, decidido como o cia decidiria.</summary>
/// <param name="Argumentos">Da linha de comando do claude: --resume ou a skill.</param>
/// <param name="Modo">O que vai para o recente (retomada, writer, memória, pr, limpo).</param>
/// <param name="Pedido">O número do pedido do Mantis, ou vazio.</param>
public sealed record Abertura(string Argumentos, string Modo, string Pedido)
{
    private const string Resume = "--resume ";

    /// <summary>O id da sessão que ela retoma; null quando abre uma nova.</summary>
    public string? Retomada =>
        Argumentos.StartsWith(Resume, StringComparison.Ordinal) ? Argumentos[Resume.Length..] : null;
}

/// <summary>
/// O que o GTerm sabe do cia (o atalho do perfil, em Modules\aliases.ps1, e o dashboard
/// Scripts\cia\cia-dash.ps1): de onde vêm os projetos, os favoritos e recentes que os dois
/// dividem, a sessão que ele retoma e como ele abre o Claude. O GTerm abre o Claude direto,
/// sem shell, com as mesmas decisões; o cia no terminal continua valendo.
/// </summary>
public static class Cia
{
    /// <summary>Desvio usado só pelos testes, para nunca lerem nem gravarem o estado real do cia.</summary>
    internal static string? PastaDeTeste { get; set; }

    /// <summary>As bases do cia ($global:CiaBases): a primeira é a da BMSoft.</summary>
    public static List<string> BasesPadrao() =>
        PastaDeTeste is null ? new() { @"D:\Projetos\DBISAM", @"D:\Projetos\Private" } : new();

    public static string EstadoPadrao() => PastaDeTeste is { } teste
        ? Path.Combine(teste, "estado.json")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Scripts", "cia", "estado.json");

    /// <summary>As favoritas do cl ($global:ClFavArq), ao lado do estado do cia.</summary>
    public static string EstadoDoClPadrao() => Path.Combine(Path.GetDirectoryName(EstadoPadrao())!, "estado-cl.json");

    /// <summary>Vazia é a conta padrão; nos testes, uma pasta sem conversa nenhuma.</summary>
    public static string ContaDasSessoesPadrao() => PastaDeTeste is { } teste ? Path.Combine(teste, ".claude") : "";

    /// <summary>
    /// As subpastas de cada base, na ordem das bases e por nome dentro de cada uma, como no
    /// dashboard do cia. Pasta oculta (.git, .vs) não é projeto; base que não existe nesta
    /// máquina fica de fora.
    /// </summary>
    public static IReadOnlyList<ProjetoDoCia> Projetos(IEnumerable<string> bases) =>
        bases.Where(b => !string.IsNullOrWhiteSpace(b)).Select(b => b.Trim().TrimEnd('\\', '/'))
            .SelectMany(b => Dentro(b, b)).ToList();

    /// <summary>
    /// As subpastas à vista de <paramref name="pasta"/>, por nome, como projetos da base. O cia
    /// lista só o primeiro nível; a seta de uma pasta sem tipo (Tools, Testes64) mostra o resto.
    /// </summary>
    public static IReadOnlyList<ProjetoDoCia> Dentro(string pasta, string @base)
    {
        try
        {
            return Visiveis(pasta).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(d => Info(d.FullName, @base)).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<ProjetoDoCia>();
        }
    }

    /// <summary>
    /// A pasta de dentro de uma base (dois níveis ou mais), lembrada como favorita, recente ou
    /// num grupo; null fora das bases, no primeiro nível ou se ela não existe mais.
    /// </summary>
    public static ProjetoDoCia? PastaDeDentro(string pasta, IEnumerable<string> bases)
    {
        var limpa = pasta.Trim().TrimEnd('\\', '/');
        var pai = Path.GetDirectoryName(limpa);
        var dela = bases.Where(b => !string.IsNullOrWhiteSpace(b)).Select(b => b.Trim().TrimEnd('\\', '/'))
            .FirstOrDefault(b => limpa.StartsWith(b + '\\', StringComparison.OrdinalIgnoreCase));
        if (dela is null || string.Equals(pai, dela, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(limpa))
            return null;
        return Info(limpa, dela);
    }

    private static ProjetoDoCia Info(string pasta, string @base)
    {
        var tipo = Tipo(pasta);
        return new ProjetoDoCia(Path.GetFileName(pasta), pasta, @base, tipo, tipo == "pasta" && TemSubpastas(pasta));
    }

    // pasta oculta (.git, .vs) não é projeto
    private static IEnumerable<DirectoryInfo> Visiveis(string pasta) =>
        new DirectoryInfo(pasta).EnumerateDirectories().Where(d => !d.Attributes.HasFlag(FileAttributes.Hidden));

    private static bool TemSubpastas(string pasta)
    {
        try
        {
            return Visiveis(pasta).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>O tipo do projeto pelos arquivos da raiz, nos mesmos critérios do cia.</summary>
    public static string Tipo(string pasta)
    {
        string[] arquivos;
        try
        {
            arquivos = Directory.GetFiles(pasta).Select(Path.GetFileName).ToArray()!;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "pasta";
        }

        bool Termina(params string[] finais) =>
            arquivos.Any(a => finais.Any(f => a.EndsWith(f, StringComparison.OrdinalIgnoreCase)));
        bool Existe(string nome) => arquivos.Any(a => a.Equals(nome, StringComparison.OrdinalIgnoreCase));

        if (Termina(".dproj", ".dpr", ".pas")) return "delphi";
        if (Termina(".sln", ".csproj")) return "csharp";
        if (Existe("go.mod")) return "go";
        if (Existe("package.json")) return "node";
        if (Termina(".py")) return "python";
        if (Termina(".ps1")) return "pwsh";
        return "pasta";
    }

    /// <summary>
    /// O ícone do tipo, em Nerd Font, com a cor do tema do Terminal-Icons (o mesmo do ls e
    /// do dashboard do cia). Delphi não existe lá: é o "D" em caixa.
    /// </summary>
    public static (string Glifo, string Cor) Icone(string tipo) => tipo switch
    {
        "delphi" => (char.ConvertFromUtf32(0xF0B0B), "#EE5F5B"),
        "csharp" => ("\uE70C", "#EE82EE"),
        "go" => ("\uE724", "#20B2AA"),
        "node" => ("\uE718", "#6B8E23"),
        "python" => ("\uE73C", "#4B8BBE"),
        "pwsh" => (char.ConvertFromUtf32(0xF07B7), "#00BFFF"),
        _ => ("\uF413", "#6C7086"),
    };

    /// <summary>O nome do tipo, ao lado da pasta no quadro do projeto.</summary>
    public static string NomeDoTipo(string tipo) => tipo switch
    {
        "delphi" => "Delphi",
        "csharp" => "C# / .NET",
        "go" => "Go",
        "node" => "Node",
        "python" => "Python",
        "pwsh" => "PowerShell",
        _ => "pasta",
    };

    /// <summary>
    /// Favoritos e recentes do estado do cia. Null quando o arquivo existe mas não se lê (o
    /// cia gravando naquele instante): quem chama fica com o que já tinha.
    /// </summary>
    public static EstadoDoCia? LerEstado(string arquivo)
    {
        JsonNode? raiz;
        try
        {
            if (!File.Exists(arquivo)) return EstadoDoCia.Vazio;
            raiz = JsonNode.Parse(File.ReadAllText(arquivo));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }

        var favoritos = Itens(raiz?["favoritos"]).Select(Texto).Where(t => t.Length > 0).ToList();
        var recentes = Itens(raiz?["recentes"])
            .Select(n => new Recente(
                Texto(n?["caminho"]) is { Length: > 0 } caminho ? caminho : Texto(n?["nome"]),
                DateTime.TryParse(Texto(n?["quando"]), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var q)
                    ? q
                    : null,
                Texto(n?["pedido"]),
                Texto(n?["modo"])))
            .Where(r => r.Referencia.Length > 0)
            .ToList();
        return new EstadoDoCia(favoritos, recentes);
    }

    /// <summary>
    /// Troca a lista de favoritos e deixa o resto do arquivo como estava (os recentes, as
    /// sessões do cim).
    /// </summary>
    public static void GravarFavoritos(string arquivo, IEnumerable<string> pastas)
    {
        var raiz = Abrir(arquivo);
        raiz["favoritos"] = new JsonArray(pastas.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray());
        Gravar(arquivo, raiz);
    }

    /// <summary>
    /// Põe o projeto na frente dos recentes, como o <c>cia-dash -Registrar</c>: um por pasta
    /// (no formato antigo, por nome) e oito no máximo.
    /// </summary>
    public static void RegistrarRecente(string arquivo, string pasta, string pedido, string modo, DateTime quando)
    {
        var raiz = Abrir(arquivo);
        var nome = Path.GetFileName(pasta.TrimEnd('\\', '/'));
        bool Mesmo(JsonNode? n) => Texto(n?["caminho"]) is { Length: > 0 } caminho
            ? caminho.Equals(pasta, StringComparison.OrdinalIgnoreCase)
            : Texto(n?["nome"]).Equals(nome, StringComparison.OrdinalIgnoreCase);

        var novo = new JsonObject
        {
            ["caminho"] = pasta,
            ["nome"] = nome,
            ["quando"] = quando.ToString("s", CultureInfo.InvariantCulture),
            ["pedido"] = pedido,
            ["modo"] = modo,
        };
        var antigos = Itens(raiz["recentes"]).Where(n => n is not null && !Mesmo(n)).Take(7).Select(n => n!.DeepClone());
        raiz["recentes"] = new JsonArray(new JsonNode?[] { novo }.Concat(antigos).ToArray());
        Gravar(arquivo, raiz);
    }

    // arquivo que não se lê não é sobrescrito: a exceção sobe e o resto do estado fica
    internal static JsonObject Abrir(string arquivo) => File.Exists(arquivo)
        ? JsonNode.Parse(File.ReadAllText(arquivo)) as JsonObject ?? new JsonObject()
        : new JsonObject();

    // em .tmp e renomeia, como o workspace: o cia nunca lê um arquivo pela metade
    internal static void Gravar(string arquivo, JsonObject raiz)
    {
        if (Path.GetDirectoryName(arquivo) is { Length: > 0 } pasta) Directory.CreateDirectory(pasta);
        var tmp = arquivo + ".tmp";
        File.WriteAllText(tmp, raiz.ToJsonString(Json), new UTF8Encoding(false));
        File.Move(tmp, arquivo, overwrite: true);
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    internal static IEnumerable<JsonNode?> Itens(JsonNode? n) => n switch
    {
        JsonArray lista => lista,
        null => Array.Empty<JsonNode?>(),
        _ => new[] { n }, // o ConvertTo-Json do PowerShell grava lista de um item só como o item
    };

    internal static string Texto(JsonNode? n) => n is JsonValue v
        ? (v.TryGetValue<string>(out var s) ? s : v.ToJsonString()).Trim()
        : "";

    /// <summary>
    /// A sessão que o cia retoma (Get-UltimaSessao do cia-dash): das dez mais recentes, a
    /// primeira que teve conversa. Aberta e fechada sem nada (sem título nem prompt) não conta.
    /// O título vem do fim do arquivo, como o cl lê, e só sem ele ali o arquivo é lido inteiro.
    /// </summary>
    /// <param name="pastaDaConta">A pasta de configuração do Claude (~\.claude).</param>
    /// <param name="medirContexto">
    /// Falso para quem só quer saber qual é a sessão (o Continuar, o Enter depois de sair): medir
    /// é ler até 4 MB do .jsonl, e essas chamadas são feitas na thread da tela.
    /// </param>
    public static UltimaSessao? UltimaSessao(string pasta, string pastaDaConta, bool medirContexto = true)
    {
        var dir = Path.Combine(pastaDaConta, "projects", Regex.Replace(pasta, "[^A-Za-z0-9]", "-"));
        List<FileInfo> arquivos;
        try
        {
            if (!Directory.Exists(dir)) return null;
            arquivos = new DirectoryInfo(dir).GetFiles("*.jsonl")
                .OrderByDescending(f => f.LastWriteTime)
                .Take(10)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        foreach (var f in arquivos)
        {
            string? titulo;
            try
            {
                titulo = SessoesDoClaude.Titulo(f.FullName, f.Length, completo: true).Titulo;
            }
            catch (IOException)
            {
                continue;
            }

            if (titulo is { Length: > 0 })
                return new UltimaSessao(Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTime,
                    (long)Math.Round(f.Length / 1024d), titulo, medirContexto ? ContextoDaSessao(f.FullName) : null);
        }
        return null;
    }

    /// <summary>
    /// O limite do <c>$global:CiaRetomarTokens</c> do cia: acima dele, a última sessão não é
    /// retomada sozinha. Cada turno relê o contexto inteiro, e as sessões retomadas dia após dia
    /// chegavam perto de 1 milhão de tokens.
    /// </summary>
    public const long LimiteParaRetomar = 150_000;

    /// <summary>
    /// A regra do cia (Test-SessaoRetomavel do cia-dash): só retoma sozinho a sessão de hoje com
    /// contexto abaixo de <see cref="LimiteParaRetomar"/>. Fora disso abre uma nova, e a antiga
    /// continua nas Sessões e no Continuar.
    /// </summary>
    public static bool Retomavel(UltimaSessao s, DateTime agora) =>
        s.Quando.Date == agora.Date && s.Contexto is { } c && c < LimiteParaRetomar;

    /// <summary>
    /// O contexto atual da sessão, em tokens: entrada e cache da última resposta do Claude, lida do
    /// fim do .jsonl, como o Get-ContextoDaSessao do cia-dash. O arquivo nunca diminui; o contexto
    /// sim, a cada /compact, e logo depois de um, sem resposta ainda, vale o postTokens dele. Null
    /// quando o trecho lido não tem nenhum dos dois (a última saída de ferramenta é enorme).
    /// </summary>
    public static long? ContextoDaSessao(string arquivo)
    {
        try
        {
            using var fluxo = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            // o tamanho é o deste instante, no mesmo arquivo aberto, como no cia-dash: o Claude
            // pode estar gravando, e com o tamanho medido à parte da leitura um trecho passava
            // por arquivo inteiro sem ser (e a sessão, por vazia)
            var tamanho = fluxo.Length;
            var fim = tamanho;
            foreach (var maximo in new long[] { 512 * 1024, 4 * 1024 * 1024 })
            {
                var inicio = Math.Max(0, tamanho - maximo);
                var bytes = new byte[fim - inicio];
                fluxo.Seek(inicio, SeekOrigin.Begin);
                var lidos = 0;
                while (lidos < bytes.Length && fluxo.Read(bytes, lidos, bytes.Length - lidos) is > 0 and var r) lidos += r;

                // sem ser o arquivo todo, a primeira linha vem cortada: fica para a janela maior,
                // que só lê até o fim dela. O que vem depois já foi visto aqui
                var corte = 0;
                if (inicio > 0)
                {
                    var quebra = Array.IndexOf(bytes, (byte)'\n', 0, lidos);
                    corte = quebra < 0 ? lidos : quebra + 1;
                    fim = inicio + corte;
                }

                if (ContextoNoTrecho(Encoding.UTF8.GetString(bytes, corte, lidos - corte)) is { } contexto) return contexto;
                if (inicio == 0) return 0; // o arquivo todo, nenhuma resposta: não há contexto
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // do fim para o começo: o que vier primeiro, o /compact ou a resposta do Claude
    private static long? ContextoNoTrecho(string trecho)
    {
        var linhas = trecho.Split('\n');
        for (var i = linhas.Length - 1; i >= 0; i--)
        {
            var l = linhas[i];
            if (l.Contains("\"subtype\":\"compact_boundary\"", StringComparison.Ordinal) &&
                PosCompactacao.Match(l) is { Success: true } pos)
                return long.Parse(pos.Groups[1].Value, CultureInfo.InvariantCulture);

            if (!l.Contains("\"type\":\"assistant\"", StringComparison.Ordinal) ||
                !l.Contains("\"usage\"", StringComparison.Ordinal) ||
                l.Contains("\"isSidechain\":true", StringComparison.Ordinal))
                continue;

            long total;
            try
            {
                // a última linha pode estar pela metade, com o Claude gravando
                if (JsonNode.Parse(l)?["message"]?["usage"] is not JsonObject uso) continue;
                long Valor(string nome) => uso[nome] is JsonValue v && v.TryGetValue<long>(out var n) ? n : 0;
                total = Valor("input_tokens") + Valor("cache_read_input_tokens") + Valor("cache_creation_input_tokens");
            }
            catch (JsonException)
            {
                continue;
            }
            if (total > 0) return total;
        }
        return null;
    }

    private static readonly Regex PosCompactacao = new("\"postTokens\":([0-9]+)", RegexOptions.Compiled);

    /// <summary>
    /// "40 mil tokens" ou "850 tokens": o Format-Tokens do cia. O "contexto ?" dele, da sessão
    /// sem medida, não tem vez aqui: o quadro mostra o tamanho do .jsonl no lugar.
    /// </summary>
    public static string Tokens(long t) => t < 1000
        ? t + " tokens"
        : Math.Round(t / 1000d).ToString(CultureInfo.InvariantCulture) + " mil tokens";

    /// <summary>
    /// O branch, as alterações e o último commit do projeto, pelo git status e pelo git log,
    /// como o dashboard do cia lê. Roda o git: chame fora da tela.
    /// </summary>
    public static InfoDoGit Git(string pasta)
    {
        if (!Directory.Exists(Path.Combine(pasta, ".git")) && !File.Exists(Path.Combine(pasta, ".git")))
            return InfoDoGit.SemGit;

        return RodarGit(pasta, "status", "--porcelain=v2", "--branch") is { } status
            ? LerGit(status, RodarGit(pasta, "log", "-1", "--format=%ct%x09%s"))
            : InfoDoGit.Recusado;
    }

    /// <summary>
    /// Quantas vezes o branch recebeu commits depois do momento dado (commit, merge, pull ou
    /// rebase), pelo reflog: lê um arquivo em vez de subir o git, para valer na árvore inteira.
    /// Um pull com vários commits conta como um. Sem reflog, zero.
    /// </summary>
    public static int CommitsDepois(string pasta, DateTime quando)
    {
        var reflog = Path.Combine(pasta, ".git", "logs", "HEAD");
        if (!File.Exists(reflog)) return 0;

        var desde = new DateTimeOffset(quando).ToUnixTimeSeconds();
        return EntradaDoReflog.Matches(SessoesDoClaude.Trecho(reflog, 64 * 1024, inicio: false))
            .Count(m => long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) > desde);
    }

    private static readonly Regex EntradaDoReflog =
        new(@"> ([0-9]+) [+-][0-9]{4}\t(?:commit|merge|pull|rebase \(finish\))", RegexOptions.Compiled);

    /// <summary>A saída do <c>git status --porcelain=v2 --branch</c> e do <c>git log -1</c> (data e assunto).</summary>
    public static InfoDoGit LerGit(string status, string? log)
    {
        string branch = "";
        int alterados = 0, ahead = 0, behind = 0;
        foreach (var linha in status.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (linha.StartsWith("# branch.head ", StringComparison.Ordinal)) branch = linha[14..];
            else if (Regex.Match(linha, @"^# branch\.ab \+(\d+) -(\d+)") is { Success: true } ab)
            {
                ahead = int.Parse(ab.Groups[1].Value, CultureInfo.InvariantCulture);
                behind = int.Parse(ab.Groups[2].Value, CultureInfo.InvariantCulture);
            }
            else if (!linha.StartsWith('#')) alterados++;
        }

        DateTime? commit = null;
        var mensagem = "";
        if (log?.Trim().Split('\t', 2) is [var segundos, var assunto] &&
            long.TryParse(segundos, NumberStyles.None, CultureInfo.InvariantCulture, out var s))
        {
            commit = DateTimeOffset.FromUnixTimeSeconds(s).LocalDateTime;
            mensagem = assunto.Trim();
        }
        return new InfoDoGit(true, false, branch, alterados, ahead, behind, commit, mensagem);
    }

    // null quando o git recusa a pasta, não responde em 10 s ou não está instalado
    private static string? RodarGit(string pasta, params string[] argumentos)
    {
        var info = new ProcessStartInfo("git")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        info.ArgumentList.Add("-C");
        info.ArgumentList.Add(pasta);
        foreach (var a in argumentos) info.ArgumentList.Add(a);
        // só olhar: o status não trava o índice de quem estiver usando o git nessa hora
        info.Environment["GIT_OPTIONAL_LOCKS"] = "0";

        try
        {
            using var git = Process.Start(info)!;
            var saida = git.StandardOutput.ReadToEndAsync();
            _ = git.StandardError.ReadToEndAsync();
            if (!git.WaitForExit(10_000))
            {
                git.Kill();
                return null;
            }
            return git.ExitCode == 0 ? saida.Result : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// O que o Open-CIA (Modules\aliases.ps1) decide ao abrir o projeto, para o GTerm chamar
    /// o Claude direto, sem shell no meio. Sem modo, retoma a última sessão com conversa só se
    /// ela for <see cref="Retomavel"/> (de hoje e pequena); <see cref="ModoContinuar"/> retoma
    /// mesmo antiga ou grande. Sem sessão a retomar, ou nos outros modos, abre na skill:
    /// /delphi-writer na base da BMSoft, /retomar nas outras, /pedido, /delphi-pr, ou nenhuma.
    /// Mudou lá, muda aqui.
    ///
    /// A exceção de propósito é o /compact que o cia manda ao continuar uma sessão grande: leva
    /// perto de um minuto para o Claude responder. Aqui é o botão Compactar da aba.
    /// </summary>
    /// <param name="modo">
    /// -Novo, -Limpo, -Pr, -Continuar, o número de um pedido, <see cref="ModoConversa"/> com o
    /// id de uma conversa, ou null.
    /// </param>
    /// <param name="ultimaSessao">Só é chamada quando o modo retoma: os .jsonl são grandes.</param>
    /// <param name="agora">O "hoje" da regra; null é o relógio. Só os testes trocam.</param>
    public static Abertura Decidir(string? modo, bool daBmsoft, Func<UltimaSessao?> ultimaSessao, DateTime? agora = null)
    {
        // a conversa escolhida no modo Sessões, como o cl <n>: o --resume dela
        if (modo is not null && modo.StartsWith(ModoConversa, StringComparison.Ordinal) &&
            modo[ModoConversa.Length..] is { Length: > 0 } id && id.All(c => char.IsAsciiHexDigit(c) || c == '-'))
            return new Abertura("--resume " + id, "retomada", "");

        var limpo = modo == "-Limpo";
        var pr = modo == "-Pr";
        var notas = modo == ModoNotas;
        var pedido = modo is { Length: > 0 } m && m.All(char.IsAsciiDigit) ? m : "";
        var sessao = modo switch
        {
            null => ultimaSessao() is { } s && Retomavel(s, agora ?? DateTime.Now) ? s : null,
            ModoContinuar => ultimaSessao(),
            _ => null,
        };

        var prompt = limpo ? null
            : pr ? "/delphi-pr"
            : notas ? "/gnotas"
            : pedido.Length > 0 ? "/pedido " + pedido
            : daBmsoft ? "/delphi-writer"
            : "/retomar";
        var argumentos = sessao is not null
            ? "--resume " + sessao.Id
            : prompt is null ? "" : Aspas(prompt);

        // o modo que o cia grava no recente
        var gravado = limpo ? "limpo" : pr ? "pr" : notas ? "gnotas"
            : sessao is not null ? "retomada" : daBmsoft ? "writer" : "memória";
        return new Abertura(argumentos, gravado, pedido);
    }

    /// <summary>
    /// Sessão nova na skill /gnotas: o Claude lê no caderno Projetos do GNotas o que falta no
    /// projeto, faz, e marca ✅ no que ficou pronto. Não existe no cia: é o botão Notas.
    /// </summary>
    public const string ModoNotas = "-Notas";

    /// <summary>O começo do modo que abre uma conversa escolhida; o resto é o id dela.</summary>
    public const string ModoConversa = "conversa:";

    /// <summary>O cia -Continuar: retoma a última sessão mesmo antiga ou grande.</summary>
    public const string ModoContinuar = "-Continuar";

    /// <summary>
    /// O modo do Enter depois de sair do Claude: a sessão que estava no terminal, grande ou não,
    /// que é o que o aviso dele promete. É a última com conversa, se foi gravada depois de o
    /// Claude subir; senão, a que ele subiu retomando (saiu sem digitar nada). Sem nenhuma das
    /// duas (abriu sem skill e saiu) é null, como o cia abriria: o -Continuar aqui retomava a
    /// última do projeto, que pode ser antiga e enorme e não era a que estava ali.
    /// </summary>
    /// <param name="ultima">A última sessão com conversa do projeto; o contexto não importa.</param>
    /// <param name="subida">Quando subiu o Claude que acabou de sair.</param>
    /// <param name="retomada">O id que ele subiu retomando (<see cref="Abertura.Retomada"/>).</param>
    public static string? ModoDoEnter(UltimaSessao? ultima, DateTime subida, string? retomada) =>
        ultima is not null && ultima.Quando >= subida ? ModoConversa + ultima.Id
        : retomada is { Length: > 0 } ? ModoConversa + retomada
        : null;

    /// <summary>
    /// O claude.exe: o do PATH, senão o do instalador nativo (%USERPROFILE%\.local\bin).
    /// Null quando não há. Os parâmetros só são trocados nos testes.
    /// </summary>
    public static string? Executavel(Func<string, bool>? existe = null, string? path = null, string? perfil = null)
    {
        existe ??= File.Exists;
        path ??= Environment.GetEnvironmentVariable("PATH") ?? "";
        perfil ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        return path.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => Path.Combine(p, "claude.exe"))
            .Append(Path.Combine(perfil, ".local", "bin", "claude.exe"))
            .FirstOrDefault(existe);
    }

    /// <summary>Entre aspas quando tem espaço: é um argumento só na linha de comando.</summary>
    public static string Aspas(string texto) =>
        texto.IndexOfAny(new[] { ' ', '\t', '"' }) < 0 ? texto : "\"" + texto.Replace("\"", "\\\"") + "\"";

    /// <summary>"agora", "há 5 min", "há 3 h", "ontem", "há 4 dias" ou a data: o Format-Rel do cia.</summary>
    public static string Quando(DateTime d, DateTime agora)
    {
        var passou = agora - d;
        if (passou.TotalMinutes < 1) return "agora";
        if (passou.TotalMinutes < 60) return $"há {(int)passou.TotalMinutes} min";
        if (d.Date == agora.Date) return $"há {(int)passou.TotalHours} h";
        if (d.Date == agora.Date.AddDays(-1)) return "ontem";
        var dias = (agora.Date - d.Date).Days;
        return dias < 30 ? $"há {dias} dias" : d.ToString("dd/MM/yyyy");
    }

    /// <summary>"340 KB" ou "1,2 MB".</summary>
    public static string Tamanho(long kb) =>
        kb >= 1024 ? (kb / 1024d).ToString("N1", CultureInfo.GetCultureInfo("pt-BR")) + " MB" : kb + " KB";
}
