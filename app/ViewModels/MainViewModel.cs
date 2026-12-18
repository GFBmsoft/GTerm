using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GTerm.Controls;
using GTerm.Models;
using GTerm.Services;

namespace GTerm.ViewModels;

/// <summary>Diálogos, implementados pela MainWindow.</summary>
public interface IDialogService
{
    Task<bool> ConfirmAsync(string title, string message);
    Task<string?> PromptAsync(string title, string label);

    /// <summary>Devolve as preferências escolhidas, ou null quando o usuário cancela.</summary>
    /// <param name="contas">Pastas de configuração do Claude onde os avisos podem ser instalados.</param>
    Task<Preferencias?> PreferenciasAsync(Preferencias atuais, IReadOnlyList<string> contas);

    /// <summary>Nome, cor e pai do grupo, ou null quando o usuário cancela.</summary>
    /// <param name="pais">Onde ele pode ficar; null numa base, que só escolhe a cor.</param>
    Task<GrupoEscolhido?> GrupoAsync(string titulo, string nome, string cor, string? paiId,
        IReadOnlyList<GrupoNaArvore>? pais);
}

public sealed record GrupoEscolhido(string Nome, string Cor, string? PaiId);

/// <param name="Fonte">Vazia usa a lista padrão.</param>
/// <param name="PainelComando">Script do painel lateral; vazio, sem painel.</param>
/// <param name="Avisar">Chamar a atenção quando um projeto fora da vista termina ou espera por você.</param>
/// <param name="Horario">O horário limite, "17:45"; vazio, sem limite.</param>
public sealed record Preferencias(string Fonte, double Tamanho, string PainelComando, bool Avisar = true, string Horario = "");

/// <summary>Uma linha da árvore: o título de um grupo ou um projeto dentro dele.</summary>
public abstract partial class LinhaDaArvore : ObservableObject
{
    /// <summary>Quanto cada nível de subgrupo recua o que está dentro dele.</summary>
    protected const double PassoDoRecuo = 14;

    /// <summary>Só a linha de projeto se escolhe: o título abre e fecha no clique, e as setas passam por ele.</summary>
    public abstract bool Selecionavel { get; }

    /// <summary>Quantos grupos há em volta: o nível principal é zero.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Recuo))]
    private int _nivel;

    public abstract Thickness Recuo { get; }

    // a marca de onde a linha arrastada vai cair: em cima ou embaixo desta
    [ObservableProperty] private bool _soltarAntes;
    [ObservableProperty] private bool _soltarDepois;
}

/// <summary>Título de grupo, minimalista: a seta, a contagem numa etiqueta na cor dele e o nome na mesma cor.</summary>
public sealed partial class GrupoDaArvore : LinhaDaArvore
{
    private readonly MainViewModel _main;
    private string _corHex = "";

    public GrupoDaArvore(MainViewModel main, string id)
    {
        _main = main;
        Id = id;
    }

    public string Id { get; }

    [ObservableProperty] private string _titulo = "";
    [ObservableProperty] private IBrush _cor = Brushes.Gray;

    /// <summary>Um grupo pode mudar de nome e de cor: o título é o mesmo a cada montagem.</summary>
    public void Pintar(string hex)
    {
        if (hex == _corHex) return;
        _corHex = hex;
        Cor = new SolidColorBrush(Color.Parse(hex));
    }

    /// <summary>É o grupo que vai receber o que está sendo arrastado.</summary>
    [ObservableProperty] private bool _alvoDeSoltar;

    public override Thickness Recuo => new(Nivel * PassoDoRecuo, 0, 0, 0);

    [ObservableProperty] private int _contagem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Seta))]
    private bool _recolhido;

    /// <summary>Seta do Segoe Fluent: para a direita recolhido, para baixo aberto.</summary>
    public string Seta => Recolhido ? Glifos.SetaFechada : Glifos.SetaAberta;

    public override bool Selecionavel => false;

    [RelayCommand] private void Alternar() => _main.AlternarGrupo(this);
}

/// <summary>Um projeto num grupo. O mesmo projeto aparece em mais de um (favorito, recente e na base).</summary>
public sealed partial class LinhaDoProjeto : LinhaDaArvore
{
    private readonly MainViewModel _main;

    public LinhaDoProjeto(MainViewModel main, ProjetoViewModel projeto, string grupo)
    {
        _main = main;
        Projeto = projeto;
        Grupo = grupo;
    }

    public ProjetoViewModel Projeto { get; }
    public string Grupo { get; }

    /// <summary>Só nos favoritos a ordem é do usuário: lá a linha sobe e desce.</summary>
    public bool NosFavoritos => Grupo == MainViewModel.GrupoFavoritos;

    /// <summary>À direita do nome, apagado: o número do favorito, quando foi aberto, a base.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemExtra))]
    private string _extra = "";

    public bool TemExtra => Extra.Length > 0;

    public override bool Selecionavel => true;

    public override Thickness Recuo => new(16 + Nivel * PassoDoRecuo, 0, 0, 0);

    /// <summary>
    /// A pasta sem tipo, numa base ou num grupo: a seta abre o que ela tem dentro, como no
    /// Explorer. Nos Favoritos, Recentes e na pesquisa a linha é só o projeto.
    /// </summary>
    [ObservableProperty] private bool _temSeta;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Seta))]
    private bool _aberta;

    public string Seta => Aberta ? Glifos.SetaAberta : Glifos.SetaFechada;

    [RelayCommand] private void AlternarPasta() => _main.AlternarPasta(Projeto);

    [RelayCommand] private void Subir() => _main.MoverFavorito(Projeto, -1);
    [RelayCommand] private void Descer() => _main.MoverFavorito(Projeto, 1);
}

/// <summary>Um projeto das bases do cia e, se já foi aberto, o terminal dele.</summary>
public sealed partial class ProjetoViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public ProjetoViewModel(ProjetoDoCia info, Projeto projeto, bool daBmsoft, MainViewModel main)
    {
        Info = info;
        Projeto = projeto;
        EhDaBmsoft = daBmsoft;
        _main = main;
        _corHex = GroupPalette.Normalizar(projeto.Cor) ?? GroupPalette.DoNome(info.Nome);
    }

    public ProjetoDoCia Info { get; private set; }

    /// <summary>
    /// O tipo lido de novo. A pasta pode nascer vazia e ganhar o .sln depois (o GImg ficou
    /// sem o ícone do C# até o GTerm ser reaberto).
    /// </summary>
    internal void MudarTipo(string tipo) => Atualizar(Info with { Tipo = tipo });

    /// <summary>Relida na base: o tipo e as subpastas mudam com a pasta.</summary>
    internal void Atualizar(ProjetoDoCia lida)
    {
        if (lida.Tipo == Info.Tipo && lida.Subpastas == Info.Subpastas) return;
        Info = Info with { Tipo = lida.Tipo, Subpastas = lida.Subpastas };
        OnPropertyChanged(nameof(Icone));
        OnPropertyChanged(nameof(CorDoIcone));
        OnPropertyChanged(nameof(Tipo));
        OnPropertyChanged(nameof(TemPastas));
    }

    /// <summary>Pasta sem tipo com subpastas: a linha dela, numa base ou num grupo, abre na árvore.</summary>
    public bool TemPastas => Info.Subpastas && Info.Tipo == "pasta";

    /// <summary>O que o projeto lembra (painel, segundo terminal) e de onde sai o arranque do shell.</summary>
    public Projeto Projeto { get; }

    public string Nome => Info.Nome;
    public string Pasta => Info.Pasta;

    /// <summary>O tipo (Delphi, C#, Go...) em Nerd Font, na cor do Terminal-Icons, como no cia.</summary>
    public string Icone => Cia.Icone(Info.Tipo).Glifo;
    public IBrush CorDoIcone => new SolidColorBrush(Color.Parse(Cia.Icone(Info.Tipo).Cor));

    /// <summary>
    /// Da primeira base, a da BMSoft: lá o cia abre na delphi-writer, e pedido do Mantis e
    /// pull request fazem sentido. Nas outras (Private) ele abre no /retomar.
    /// </summary>
    public bool EhDaBmsoft { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RotuloDoFavorito), nameof(GlifoDoFavorito))]
    private bool _favorito;

    public string RotuloDoFavorito => Favorito ? "Tirar dos favoritos" : "Favoritar";

    /// <summary>A estrela da linha na árvore, do Segoe Fluent: cheia nos favoritos, vazada nos outros.</summary>
    public string GlifoDoFavorito => Favorito ? Glifos.EstrelaCheia : Glifos.Estrela;

    /// <summary>
    /// A cor do projeto, a da aba dele. Sem escolha, uma da paleta tirada do nome, pela
    /// mesma conta do GTest: o projeto tem a mesma cor nos dois.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cor), nameof(Fundo), nameof(FundoDaAba), nameof(BordaDaAba), nameof(FundoDaBarra), nameof(BordaDaBarra))]
    private string _corHex;

    private Color CorBase => Color.Parse(CorHex);
    public IBrush Cor => new SolidColorBrush(CorBase);

    // fundo da aba da frente: a cor esmaecida
    public IBrush Fundo => new SolidColorBrush(CorBase, 0.22);

    // o cabeçalho do cartão do terminal, com os botões da aba: o tom da aba, mais leve. A borda é a
    // moldura do cartão inteiro, e a da ficha da aba à frente: uma cor só liga as duas
    public IBrush FundoDaBarra => new SolidColorBrush(CorBase, 0.07);
    public IBrush BordaDaBarra => new SolidColorBrush(CorBase, 0.55);

    /// <summary>A aba dele é a da frente: ganha o fundo e o contorno na cor do projeto.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FundoDaAba), nameof(BordaDaAba))]
    private bool _aVista;

    public IBrush FundoDaAba => AVista ? Fundo : Brushes.Transparent;
    public IBrush BordaDaAba => AVista ? BordaDaBarra : Brushes.Transparent;

    /// <summary>A última sessão com conversa do projeto; null sem nenhuma.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RotuloDeAbrir), nameof(TextoDaSessao), nameof(TemTextoDaSessao),
        nameof(TemSessao), nameof(QuandoDaSessao), nameof(TamanhoDaSessao), nameof(Retomavel), nameof(PodeContinuar))]
    private UltimaSessao? _ultimaSessao;

    /// <summary>A sessão já foi procurada: até lá, o texto embaixo do botão fica vazio.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDaSessao), nameof(TemTextoDaSessao))]
    private bool _sessaoLida;

    // o relógio da janela: o "de hoje" da regra e o "há 2 h" dos textos saem do mesmo lugar
    private DateTime Agora => _main.Relogio();

    /// <summary>
    /// A sessão lida de novo. Pode ser a mesma, e aí ninguém seria avisado, mas o "de hoje" da
    /// regra e o "há 2 h" do texto andam com o relógio: com o app aberto de um dia para o outro,
    /// o botão seguia dizendo "Retomar a sessão" e o clique abria uma nova.
    /// </summary>
    public void MostrarSessao(UltimaSessao? sessao)
    {
        var mesma = SessaoLida && Equals(UltimaSessao, sessao);
        UltimaSessao = sessao;
        SessaoLida = true;
        if (!mesma) return;

        foreach (var nome in new[]
                 {
                     nameof(Retomavel), nameof(PodeContinuar), nameof(RotuloDeAbrir), nameof(TextoDaSessao),
                     nameof(TemTextoDaSessao), nameof(QuandoDaSessao),
                 })
            OnPropertyChanged(nome);
    }

    /// <summary>
    /// A última sessão é de hoje e pequena (<see cref="Cia.Retomavel"/>): sem nada a fazer no
    /// GNotas, o botão de abrir a retoma.
    /// </summary>
    public bool Retomavel => UltimaSessao is { } s && Cia.Retomavel(s, Agora);

    /// <summary>
    /// Há uma sessão que o abrir não retoma (antiga, grande, ou o abrir vai para as Notas): o
    /// Continuar retoma mesmo assim.
    /// </summary>
    public bool PodeContinuar => UltimaSessao is not null && (!Retomavel || AbreNasNotas);

    public string RotuloDeAbrir => AbreNasNotas ? "Abrir nas Notas" : Retomavel ? "Retomar a sessão" : "Abrir o Claude";

    /// <summary>A dica do botão de abrir, com o limite que a regra usa de verdade.</summary>
    public static string DicaDeAbrir { get; } =
        "Com o que fazer na nota do GNotas, abre na /gnotas. Sem nada pendente, abre como o cia: " +
        "retoma a última sessão só se ela for de hoje e tiver menos de " +
        Cia.Tokens(Cia.LimiteParaRetomar) + " de contexto";

    private string Skill => EhDaBmsoft ? "na /delphi-writer" : "no /retomar, com a memória do projeto";

    /// <summary>
    /// Embaixo do botão de abrir, o que o cia vai fazer de diferente: sem sessão, ou com uma
    /// antiga ou grande, a skill numa sessão nova. A sessão em si está no quadro.
    /// </summary>
    public string TextoDaSessao => AbreNasNotas
            ? $"{TextoDaNota}: abre na /gnotas." + (Retomavel ? " A sessão de hoje fica no Continuar a última." : "")
        : !SessaoLida || Retomavel ? ""
        : UltimaSessao is not { } s ? "Nenhuma sessão com conversa: abre " + Skill
        : $"A última sessão {PorQueNaoRetoma(s)}: abre uma sessão nova {Skill}. Ela fica guardada.";

    private string PorQueNaoRetoma(UltimaSessao s)
    {
        var antiga = s.Quando.Date != Agora.Date;
        var tamanho = s.Contexto is { } c
            ? (c >= Cia.LimiteParaRetomar ? "tem " + Cia.Tokens(c) + " de contexto" : "")
            : "não teve o contexto medido";
        return (antiga, tamanho.Length > 0) switch
        {
            (true, true) => "não é de hoje e " + tamanho,
            (true, false) => "não é de hoje",
            _ => tamanho,
        };
    }

    public bool TemTextoDaSessao => TextoDaSessao.Length > 0;

    // ------------------------------------------------------------ o quadro do projeto parado

    // o quadro do dashboard do cia, ao lado da lista: o git, o CLAUDE.md, a sessão e a
    // última abertura. Lido a cada vez que o projeto parado é escolhido

    /// <summary>Delphi, C# / .NET, Go...: ao lado da pasta, na cor do ícone.</summary>
    public string Tipo => Cia.NomeDoTipo(Info.Tipo);

    /// <summary>Null até o git ser lido: o quadro mostra "carregando…".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GitLido), nameof(SemGit), nameof(GitRecusou), nameof(ComGit), nameof(Limpo),
        nameof(Alterado), nameof(TextoDasAlteracoes), nameof(AFrenteAtras), nameof(TemCommit), nameof(TextoDoCommit),
        nameof(SituacaoDaRevisao), nameof(RevisaoForaDeDia), nameof(DicaDaMarcaDeRevisao))]
    private InfoDoGit? _git;

    // ------------------------------------------------------------ o code review que já passou

    /// <summary>O último /code-review terminado do projeto; null sem nenhum.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRevisaoAnterior), nameof(RevisaoDesatualizada), nameof(SituacaoDaRevisao),
        nameof(RevisaoForaDeDia))]
    private RevisaoDoProjeto? _ultimaRevisao;

    public bool TemRevisaoAnterior => UltimaRevisao is not null;

    /// <summary>Entraram commits depois dela: a marca da árvore fica amarela.</summary>
    public bool RevisaoDesatualizada => UltimaRevisao is { CommitsDepois: > 0 };

    public string TextoDaRevisaoAnterior =>
        UltimaRevisao is { } r ? "code review " + Cia.Quando(r.Quando, Agora) : "";

    /// <summary>"3 commits depois", "2 arquivos alterados" ou "em dia"; os alterados só com o git lido.</summary>
    public string SituacaoDaRevisao => UltimaRevisao switch
    {
        null => "",
        { CommitsDepois: 1 } => "1 commit depois",
        { CommitsDepois: > 1 and var n } => n + " commits depois",
        _ => Alterado ? TextoDasAlteracoes : "em dia",
    };

    public bool RevisaoForaDeDia => RevisaoDesatualizada || (TemRevisaoAnterior && Alterado);

    public string DicaDaMarcaDeRevisao => $"{TextoDaRevisaoAnterior} · {SituacaoDaRevisao}";

    /// <summary>Relida, ela pode ser a mesma: o "há 2 h" do texto é que anda.</summary>
    public void MostrarRevisao(RevisaoDoProjeto? revisao)
    {
        UltimaRevisao = revisao;
        OnPropertyChanged(nameof(TextoDaRevisaoAnterior));
        OnPropertyChanged(nameof(DicaDaMarcaDeRevisao));
    }

    public bool GitLido => Git is not null;
    public bool SemGit => Git is { Repositorio: false };
    public bool GitRecusou => Git is { Erro: true };
    public bool ComGit => Git is { Repositorio: true, Erro: false };
    public bool Limpo => ComGit && Git!.Alterados == 0;
    public bool Alterado => ComGit && Git!.Alterados > 0;

    public string TextoDasAlteracoes => Git?.Alterados == 1 ? "1 arquivo alterado" : $"{Git?.Alterados} arquivos alterados";

    /// <summary>Commits a mandar e a receber, "↑2  ↓1"; vazio quando está em dia.</summary>
    public string AFrenteAtras => string.Join("  ", new[]
    {
        Git?.Ahead > 0 ? "↑" + Git.Ahead : "",
        Git?.Behind > 0 ? "↓" + Git.Behind : "",
    }.Where(t => t.Length > 0));

    public bool TemCommit => ComGit && Git!.Commit is not null;
    public string TextoDoCommit => Git?.Commit is { } c ? "último commit " + Cia.Quando(c, Agora) : "";

    [ObservableProperty] private bool _temClaudeMd;

    public bool TemSessao => UltimaSessao is not null;
    public string QuandoDaSessao => UltimaSessao is { } s ? "sessão " + Cia.Quando(s.Quando, Agora) : "";
    // o contexto é o que pesa a cada turno; sem ele medido, o tamanho do .jsonl
    public string TamanhoDaSessao => UltimaSessao is { } s
        ? s.Contexto is { } c ? Cia.Tokens(c) : Cia.Tamanho(s.KB)
        : "";

    /// <summary>A última vez que o cia (ou o GTerm) abriu o projeto: o recente dele.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemAbertura), nameof(TextoDaAbertura), nameof(DetalheDaAbertura))]
    private Recente? _ultimaAbertura;

    public bool TemAbertura => UltimaAbertura is not null;

    public string TextoDaAbertura => UltimaAbertura?.Quando is { } q ? "aberto " + Cia.Quando(q, Agora) : "aberto";

    /// <summary>" · pedido 6529 (writer)": o pedido e o modo, como o cia mostra.</summary>
    public string DetalheDaAbertura => UltimaAbertura is not { } r ? ""
        : (r.Pedido.Length > 0 ? " · pedido " + r.Pedido : "") + (r.Modo.Length > 0 ? $" ({r.Modo})" : "");

    /// <summary>Null até o terminal do projeto ser iniciado, e depois de encerrado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Parado), nameof(TemTerminal), nameof(Vivo), nameof(Rodando), nameof(Aguardando), nameof(Concluido), nameof(Erro))]
    private TerminalSessao? _sessao;

    /// <summary>Sem terminal: a linha mostra o botão de abrir no lugar do ponto de estado.</summary>
    public bool Parado => Sessao is null;

    /// <summary>Tem terminal, vivo ou encerrado: o menu oferece encerrar.</summary>
    public bool TemTerminal => Sessao is not null;

    /// <summary>O painel lateral deste projeto, quando aberto.</summary>
    public TerminalSessao? PainelSessao { get; set; }

    /// <summary>O segundo terminal deste projeto, quando aberto.</summary>
    public TerminalSessao? AuxiliarSessao { get; set; }

    /// <summary>
    /// Terminou ou ficou esperando por você enquanto outro projeto (ou outra janela) estava
    /// na frente: o nome fica em destaque até o projeto ser visto.
    /// </summary>
    [ObservableProperty] private bool _pedeAtencao;

    /// <summary>Há um shell aberto: é o que pede confirmação antes de encerrar.</summary>
    public bool Vivo => Sessao is { Encerrada: false };

    // um por cor do ponto na árvore; nenhum ligado = terminal parado no prompt
    public bool Rodando => Sessao?.Estado == EstadoDoTerminal.Rodando;
    public bool Aguardando => Sessao?.Estado == EstadoDoTerminal.Aguardando;
    public bool Concluido => Sessao?.Estado == EstadoDoTerminal.Concluido;
    public bool Erro => Sessao?.Estado == EstadoDoTerminal.Erro;

    partial void OnSessaoChanged(TerminalSessao? oldValue, TerminalSessao? newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= SessaoMudou;
        if (newValue is not null) newValue.PropertyChanged += SessaoMudou;
        CompactarCommand.NotifyCanExecuteChanged();
        RevisarCommand.NotifyCanExecuteChanged();
    }

    private void SessaoMudou(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TerminalSessao.EsperaComando))
        {
            CompactarCommand.NotifyCanExecuteChanged();
            RevisarCommand.NotifyCanExecuteChanged();
        }
        if (e.PropertyName is not (nameof(TerminalSessao.Encerrada) or nameof(TerminalSessao.Estado))) return;
        OnPropertyChanged(nameof(Vivo));
        OnPropertyChanged(nameof(Rodando));
        OnPropertyChanged(nameof(Aguardando));
        OnPropertyChanged(nameof(Concluido));
        OnPropertyChanged(nameof(Erro));
        _main.EstadoMudou(this);
    }

    // os comandos ficam aqui porque o menu de contexto é um popup: de dentro dele não se
    // alcança o DataContext da janela por $parent
    [RelayCommand] private Task Iniciar() => _main.IniciarAsync(this);
    [RelayCommand] private Task AbrirClaude() => _main.AbrirAsync(this);
    [RelayCommand] private Task SessaoNova() => _main.AbrirAsync(this, "-Novo");
    [RelayCommand] private Task Continuar() => _main.AbrirAsync(this, Cia.ModoContinuar);
    [RelayCommand] private Task SemSkill() => _main.AbrirAsync(this, "-Limpo");
    [RelayCommand] private Task PullRequest() => _main.AbrirAsync(this, "-Pr");
    [RelayCommand] private Task Pedido() => _main.AbrirPedidoAsync(this);
    [RelayCommand] private Task Notas() => _main.AbrirAsync(this, Cia.ModoNotas);
    [RelayCommand] private void Favoritar() => _main.AlternarFavorito(this);
    [RelayCommand] private Task Encerrar() => _main.EncerrarAsync(this);

    // ------------------------------------------------------------ o que falta, no GNotas

    /// <summary>
    /// A nota do projeto no caderno Projetos do GNotas; null sem ela. Relida a cada escolha do
    /// projeto parado e quando a aba dele vem para a frente: é o que mostra o botão Notas.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemNota), nameof(TextoDaNota), nameof(DetalheDaNota), nameof(FeitosDaNota),
        nameof(TemFeitosNaNota), nameof(DicaDasNotas), nameof(AbreNasNotas), nameof(NotasAParte),
        nameof(RotuloDeAbrir), nameof(TextoDaSessao), nameof(TemTextoDaSessao), nameof(PodeContinuar))]
    private NotaDoProjeto? _nota;

    public bool TemNota => Nota is not null;

    /// <summary>
    /// O ▶ abre na /gnotas: a nota do projeto tem o que fazer. Vem antes da regra do cia (pedido
    /// do usuário, 19/11/2026), e sem nada pendente abre como ele. Não existe no cia.
    /// </summary>
    public bool AbreNasNotas => Nota is { Pendentes: > 0 };

    /// <summary>A pílula Notas do quadro: com o que fazer na nota, quem abre nela é o botão principal.</summary>
    public bool NotasAParte => TemNota && !AbreNasNotas;

    public string TextoDaNota => Nota?.Pendentes switch
    {
        null => "",
        0 => "nada a fazer no GNotas",
        1 => "1 a fazer no GNotas",
        var n => $"{n} a fazer no GNotas",
    };

    /// <summary>O primeiro que falta, como está na nota.</summary>
    public string DetalheDaNota => Nota?.Itens.FirstOrDefault(i => !i.Feito)?.Texto ?? "";

    public bool TemFeitosNaNota => Nota is { Feitos: > 0 };
    public string FeitosDaNota => Nota?.Feitos == 1 ? "1 feito" : $"{Nota?.Feitos} feitos";

    public string DicaDasNotas =>
        $"Sessão nova na /gnotas: o Claude lê o que falta na nota {Nome} do caderno {GNotas.Caderno} do GNotas, " +
        $"faz, e marca {GNotas.Feito} no que ficou pronto" + (Nota is not null ? $" ({TextoDaNota.Replace(" no GNotas", "")})" : "");

    /// <summary>
    /// O /compact, quando o usuário pede: abrir não compacta mais sozinho. Só com o Claude
    /// parado, porque o Ctrl+C que vai antes do comando interromperia o que ele estivesse fazendo.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeCompactar))]
    private Task Compactar() => Sessao?.ComandoAsync("/compact") ?? Task.CompletedTask;

    private bool PodeCompactar() => Sessao?.EsperaComando == true;

    /// <summary>O /code-review desta conversa; null sem nenhum recente.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemRevisao), nameof(PercentualDaRevisao), nameof(RevisaoRodando), nameof(RevisaoConcluida), nameof(RevisaoParada),
        nameof(RotuloDaRevisao), nameof(DicaDaRevisao))]
    [NotifyCanExecuteChangedFor(nameof(RevisarCommand))]
    private Revisao? _revisao;

    public bool TemRevisao => Revisao is not null;
    public int PercentualDaRevisao => Revisao?.Percentual ?? 0;
    public bool RevisaoRodando => Revisao?.Estado == EstadoDaRevisao.Rodando;
    public bool RevisaoConcluida => Revisao?.Estado == EstadoDaRevisao.Concluida;
    public bool RevisaoParada => Revisao?.Estado == EstadoDaRevisao.Parada;

    public string RotuloDaRevisao => Revisao switch
    {
        null => "Code review",
        { Estado: EstadoDaRevisao.Rodando } r => $"Revisão ~{r.Percentual}%",
        { Estado: EstadoDaRevisao.Concluida } r => "Revisado · " + RevisoesDoClaude.Tempo(r.Duracao),
        _ => "Revisão parada",
    };

    public string DicaDaRevisao => Revisao switch
    {
        null => "Manda o /code-review ao Claude, que revisa em segundo plano. Disponível com ele parado, esperando um pedido",
        { Estado: EstadoDaRevisao.Rodando } r =>
            $"Code review em andamento há {RevisoesDoClaude.Tempo(r.Duracao)}, com {r.Passos} passos. O percentual é uma estimativa: a revisão não informa em que fase está, e a conta usa {DeOndeVemOTempo(r)}",
        { Estado: EstadoDaRevisao.Concluida } r =>
            $"Concluído em {RevisoesDoClaude.Tempo(r.Duracao)}, com {r.Passos} passos. O resultado está no terminal. Clique para revisar de novo",
        _ => "O code review foi interrompido. Clique para revisar de novo",
    };

    private static string DeOndeVemOTempo(Revisao r) => r.Amostras switch
    {
        0 => $"{RevisoesDoClaude.Tempo(r.Tipico)}, um valor padrão enquanto não há revisão terminada",
        1 => $"os {RevisoesDoClaude.Tempo(r.Tipico)} da revisão anterior",
        var n => $"os {RevisoesDoClaude.Tempo(r.Tipico)} típicos de {n} revisões anteriores",
    };

    /// <summary>O /code-review, pelo botão. Com um já rodando, espera ele terminar.</summary>
    [RelayCommand(CanExecute = nameof(PodeRevisar))]
    private Task Revisar() => Sessao?.ComandoAsync("/code-review") ?? Task.CompletedTask;

    private bool PodeRevisar() => PodeCompactar() && !RevisaoRodando;

    /// <summary>O clique na aba: traz o projeto para a frente.</summary>
    [RelayCommand] private void Mostrar() => _main.Ver(this);

}

public sealed partial class MainViewModel : ObservableObject
{
    public const string GrupoFavoritos = "favoritos";
    public const string GrupoRecentes = "recentes";
    public const string GrupoResultados = "resultados";
    public const string GrupoOcultos = "ocultos";

    private readonly IDialogService _dialogos;
    private readonly Workspace _workspace;

    // os vigias de pasta avisam de outra thread
    private readonly Dispatcher _ui = Dispatcher.UIThread;

    /// <summary>Todos os projetos das bases, na ordem delas.</summary>
    public ObservableCollection<ProjetoViewModel> Projetos { get; } = new();

    /// <summary>A árvore achatada: títulos de grupo e, dos grupos abertos, os projetos.</summary>
    public ObservableCollection<LinhaDaArvore> Linhas { get; } = new();

    /// <summary>A linha escolhida na árvore. Mudar de linha muda o projeto à vista.</summary>
    [ObservableProperty] private LinhaDaArvore? _linhaSelecionada;

    /// <summary>O que se digita em cima da árvore: com texto, ela vira a lista dos que batem.</summary>
    [ObservableProperty] private string _filtro = "";

    /// <summary>Terminais abertos, todos vivos; só o do projeto selecionado aparece.</summary>
    public ObservableCollection<TerminalSessao> Sessoes { get; } = new();

    /// <summary>Painéis laterais abertos, um por projeto; também só aparece o do selecionado.</summary>
    public ObservableCollection<TerminalSessao> Paineis { get; } = new();

    [ObservableProperty] private ProjetoViewModel? _selecionado;

    /// <summary>O que aparece no lugar do terminal quando não há um para mostrar.</summary>
    [ObservableProperty] private string? _aviso;

    /// <summary>O projeto à vista não tem terminal: no lugar dele, os jeitos de abrir o Claude.</summary>
    public bool MostrarParado => ProjetoAVista is { Sessao: null };

    /// <summary>
    /// O projeto cujo terminal (ou quadro) aparece: o selecionado, a não ser que uma conversa
    /// do modo Sessões esteja à vista no lugar dele.
    /// </summary>
    private ProjetoViewModel? ProjetoAVista => SessaoAVista is null ? Selecionado : null;

    /// <summary>A escolhida na frente e, atrás, a lista padrão: é o que cobre fonte desinstalada.</summary>
    public string Fonte => _workspace.Fonte is { Length: > 0 } f ? f + "," + FontePadrao : FontePadrao;
    public double TamanhoDaFonte => _workspace.TamanhoDaFonte;

    /// <summary>O tamanho, que é em pontos, no que o terminal desenha (1 pt = 4/3 px).</summary>
    public double TamanhoEmPixels => _workspace.TamanhoDaFonte * 4 / 3;

    // Nerd Font na frente: os ícones do prompt (oh-my-posh, starship) e de TUIs vivem na
    // área privada do Unicode, que a Cascadia Mono pura não tem
    public const string FontePadrao = "CaskaydiaCove NFM,CaskaydiaMono Nerd Font,JetBrainsMono NFM,Cascadia Mono,Consolas";

    /// <summary>Segundos terminais abertos, um por projeto; também só aparece o do selecionado.</summary>
    public ObservableCollection<TerminalSessao> Auxiliares { get; } = new();

    public bool HaTerminalRodando => Projetos.Any(p => p.Vivo || p.AuxiliarSessao is { Encerrada: false });

    public bool AuxiliarVisivel => ProjetoAVista?.AuxiliarSessao is not null;

    /// <summary>O segundo terminal acompanha o do projeto: só existe com ele iniciado.</summary>
    public bool PodeAuxiliar => ProjetoAVista?.Sessao is not null;

    /// <summary>Há um script de painel nas preferências: o botão do painel aparece.</summary>
    public bool TemPainel => !string.IsNullOrWhiteSpace(_workspace.PainelComando);

    public bool PainelVisivel => ProjetoAVista?.PainelSessao is not null;

    /// <summary>Os projetos com o Claude aberto, na ordem em que foram abertos: as abas e o Ctrl+Tab.</summary>
    public ObservableCollection<ProjetoViewModel> Abertos { get; } = new();

    /// <summary>O projeto da aba da frente: a barra embaixo das abas tem os botões dele.</summary>
    public ProjetoViewModel? AbaAtiva => ProjetoAVista is { Sessao: not null } p ? p : null;

    public bool TemAbaAtiva => AbaAtiva is not null;

    private EstadoDoCia _estado = EstadoDoCia.Vazio;
    private List<ProjetoViewModel> _favoritos = new();

    public MainViewModel(IDialogService dialogos)
    {
        _dialogos = dialogos;
        _workspace = WorkspaceStore.Load();
        Atualizador.LimparAntigo();
        _releitura = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _releitura.Tick += (_, _) => Reler();
        _releituraDasSessoes = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _releituraDasSessoes.Tick += (_, _) => _ = CarregarSessoesAsync();
        _vigiaDasRevisoes = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        var tiques = 0;
        _vigiaDasRevisoes.Tick += (_, _) =>
        {
            _ = LerRevisoesAsync();
            _ = LerAgentesAsync();
            _ = PausarNoHorarioAsync();

            // o limite da sessão do plano a cada 30 s
            if (++tiques % 15 == 0) _ = PausarNoLimiteAsync();

            // as marcas da árvore a cada minuto: a revisão pode ter sido feita em outro terminal
            if (tiques % 30 != 0) return;
            _ = LerRevisoesDosProjetosAsync();

            // e a sessão do projeto parado à vista: o dia vira e o cia do terminal a faz crescer,
            // e o botão tem de dizer o que o clique vai fazer
            if (Selecionado is { Sessao: null } parado) _ = LerSessaoAsync(parado);
        };
        _vigiaDasRevisoes.Start();
        IniciarConsumo();

        CarregarProjetos();
        CarregarEstado();
        CarregarFavoritas();
        Remontar();
        Vigiar();

        Selecionado = Projetos.FirstOrDefault(p => Mesma(p.Pasta, _workspace.UltimaPasta));
        if (Selecionado is null) AtualizarAviso();
    }

    partial void OnSelecionadoChanged(ProjetoViewModel? value)
    {
        // selecionar não sobe o shell: o Claude do projeto só abre quando o usuário manda
        if (value is not null && !Mesma(_workspace.UltimaPasta, value.Pasta))
        {
            _workspace.UltimaPasta = value.Pasta;
            Salvar();
        }

        MarcarLinha();
        AtualizarAviso();
        Mostrar();
        Visto();
        OnPropertyChanged(nameof(MostrarParado));
        if (value is { Sessao: null }) _ = CarregarQuadroAsync(value);
        // aberto, sem quadro: o tipo é relido mesmo assim (o Claude pode ter criado o .sln na pasta vazia)
        else value?.MudarTipo(Cia.Tipo(value.Pasta));
    }

    partial void OnLinhaSelecionadaChanged(LinhaDaArvore? value)
    {
        // a lista solta a seleção quando a linha some (grupo recolhido): o projeto continua à vista
        if (value is LinhaDoProjeto l && l.Projeto != Selecionado) Selecionado = l.Projeto;
        else if (value is LinhaDaSessao s) SessaoAVista = s;
    }

    /// <summary>
    /// Traz o projeto para a frente: o terminal dele, ou o quadro, no lugar da conversa que
    /// estivesse à vista. É o clique na aba, o Ctrl+Tab e o Ctrl+número.
    /// </summary>
    public void Ver(ProjetoViewModel p)
    {
        SessaoAVista = null;
        Selecionado = p;
    }

    partial void OnFiltroChanged(string value) => Remontar();

    /// <summary>
    /// O quadro do projeto parado: a sessão que o cia vai retomar (o botão de abrir diz o que
    /// acontece), o git e o CLAUDE.md. Lidos fora da tela: os .jsonl das sessões passam de
    /// megabytes, e o git status demora em repositório grande.
    /// </summary>
    internal async Task CarregarQuadroAsync(ProjetoViewModel p)
    {
        var git = Task.Run(() => Cia.Git(p.Pasta));
        p.MudarTipo(Cia.Tipo(p.Pasta));
        p.TemClaudeMd = File.Exists(Path.Combine(p.Pasta, "CLAUDE.md"));
        await LerNotaAsync(p);
        await LerSessaoAsync(p);
        p.Git = await git;

        var contaDasRevisoes = ClaudeHooks.PastaDaConta(_workspace.ContaDasSessoes);
        p.MostrarRevisao(await Task.Run(() => _revisoes.UltimaDoProjeto(contaDasRevisoes, p.Pasta)));
    }

    /// <summary>A pasta das notas do GNotas; null quando ele não está nesta máquina.</summary>
    public string? PastaDasNotas => GNotas.Pasta(_workspace.PastaDoGNotas);

    /// <summary>O arquivo da nota do projeto no caderno Projetos do GNotas; null sem ela.</summary>
    internal string? ArquivoDaNota(ProjetoViewModel p) => GNotas.NotaDo(PastaDasNotas, p.Nome);

    /// <summary>O que falta no projeto, pela nota dele no GNotas, lido fora da tela.</summary>
    internal async Task LerNotaAsync(ProjetoViewModel p) =>
        p.Nota = await Task.Run(() => ArquivoDaNota(p) is { } arquivo ? GNotas.Ler(arquivo) : null);

    /// <summary>A sessão que o abrir retomaria, com o contexto medido, lida fora da tela.</summary>
    internal async Task LerSessaoAsync(ProjetoViewModel p) =>
        p.MostrarSessao(await Task.Run(() => UltimaSessaoDe(p, medirContexto: true)));

    private static UltimaSessao? UltimaSessaoDe(ProjetoViewModel p, bool medirContexto) =>
        Cia.UltimaSessao(p.Pasta, ClaudeHooks.PastaDaConta(p.Projeto.Conta), medirContexto);

    /// <summary>
    /// O relógio do "de hoje" da regra de retomar e dos "há 2 h" do quadro. Só os testes trocam:
    /// com o da máquina, o que eles afirmam mudaria na virada do dia.
    /// </summary>
    internal Func<DateTime> Relogio { get; set; } = () => DateTime.Now;

    // ------------------------------------------------------------ projetos e árvore

    private static bool Mesma(string? a, string? b) =>
        string.Equals(a?.Trim().TrimEnd('\\', '/'), b?.Trim().TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Os projetos das bases. Quem já existia fica com o mesmo view model (e o terminal
    /// dele); a pasta que sumiu com o terminal aberto continua até o terminal ser encerrado.
    /// </summary>
    private void CarregarProjetos()
    {
        var infos = Cia.Projetos(_workspace.Bases).ToList();
        infos.AddRange(DasPastasAbertas(infos));
        infos.AddRange(LembradasDeDentro(infos.Select(i => i.Pasta)));

        var novos = infos
            .Select(info =>
            {
                if (Projetos.FirstOrDefault(p => Mesma(p.Pasta, info.Pasta)) is not { } p) return Novo(info);
                p.Atualizar(info);
                return p;
            })
            .ToList();
        novos.AddRange(Abertos.Where(p => !novos.Contains(p)));

        Projetos.Clear();
        foreach (var p in novos) Projetos.Add(p);
    }

    // da primeira base, a da BMSoft, também quando a pasta está mais para dentro: o cia decide pelo caminho
    private ProjetoViewModel Novo(ProjetoDoCia info) =>
        new(info, PreferenciasDe(info), Mesma(info.Base, _workspace.Bases.FirstOrDefault()), this);

    private bool PastaAberta(string pasta) => _workspace.PastasAbertas.Any(a => Mesma(a, pasta));

    /// <summary>O que as pastas abertas na árvore têm dentro, e o das abertas lá dentro.</summary>
    private List<ProjetoDoCia> DasPastasAbertas(IEnumerable<ProjetoDoCia> pastas)
    {
        var achadas = new List<ProjetoDoCia>();
        foreach (var p in pastas.Where(p => p.Subpastas && PastaAberta(p.Pasta)))
        {
            var dentro = Cia.Dentro(p.Pasta, p.Base);
            achadas.AddRange(dentro);
            achadas.AddRange(DasPastasAbertas(dentro));
        }
        return achadas;
    }

    /// <summary>
    /// As pastas de dentro (Tools\FixRec) que a árvore precisa conhecer mesmo com a de cima
    /// fechada: favoritas, recentes, num grupo, ocultas ou a última à vista.
    /// </summary>
    private List<ProjetoDoCia> LembradasDeDentro(IEnumerable<string> conhecidas)
    {
        var vistas = conhecidas.ToHashSet(Chaves);
        return _estado.Favoritos
            .Concat(_estado.Recentes.Select(r => r.Referencia))
            .Concat(_workspace.Grupos.SelectMany(g => g.Itens))
            .Concat(_workspace.Ocultos)
            .Append(_workspace.UltimaPasta ?? "")
            .Where(l => !vistas.Contains(l.Trim().TrimEnd('\\', '/')))
            .Select(l => Cia.PastaDeDentro(l, _workspace.Bases))
            .OfType<ProjetoDoCia>()
            .Where(i => vistas.Add(i.Pasta))
            .ToList();
    }

    /// <summary>
    /// A seta da pasta sem tipo: abre na árvore o que ela tem dentro, lido agora do disco, ou
    /// fecha. A árvore lembra as abertas.
    /// </summary>
    public void AlternarPasta(ProjetoViewModel p)
    {
        if (_workspace.PastasAbertas.RemoveAll(a => Mesma(a, p.Pasta)) == 0) _workspace.PastasAbertas.Add(p.Pasta);
        Salvar();
        CarregarProjetos();
        CarregarEstado();
        Remontar();
    }

    private Projeto PreferenciasDe(ProjetoDoCia info)
    {
        var p = _workspace.Projetos.FirstOrDefault(x => Mesma(x.Pasta, info.Pasta)) ?? new Projeto { Pasta = info.Pasta };

        // o cia vale para todos: o shell é o das preferências, sem comando próprio nem outra conta
        p.Nome = info.Nome;
        p.Shell = _workspace.Shell;
        p.Comando = "";
        p.Conta = "";
        return p;
    }

    // só entra no workspace quem tem algo a lembrar
    private void Guardar(ProjetoViewModel p)
    {
        if (!_workspace.Projetos.Contains(p.Projeto)) _workspace.Projetos.Add(p.Projeto);
    }

    /// <summary>Favoritos e recentes do cia. Arquivo ilegível no momento: fica o que já havia.</summary>
    private void CarregarEstado()
    {
        if (Cia.LerEstado(_workspace.EstadoDoCia) is { } lido) _estado = lido;

        // favorito ou recente de uma pasta de dentro, com a de cima fechada na árvore
        foreach (var info in LembradasDeDentro(Projetos.Select(p => p.Pasta))) Projetos.Add(Novo(info));

        _favoritos =_estado.Favoritos.Select(Achar).OfType<ProjetoViewModel>().Distinct().ToList();
        var aberturas = _estado.Recentes
            .Select(r => (P: Achar(r.Referencia), R: r))
            .Where(x => x.P is not null)
            .DistinctBy(x => x.P)
            .ToDictionary(x => x.P!, x => x.R);
        foreach (var p in Projetos)
        {
            p.Favorito = _favoritos.Contains(p);
            p.UltimaAbertura = aberturas.GetValueOrDefault(p);
        }
    }

    /// <summary>Pelo caminho; no formato antigo do estado do cia, pelo nome (vale a primeira base).</summary>
    private ProjetoViewModel? Achar(string referencia) =>
        Projetos.FirstOrDefault(p => Mesma(p.Pasta, referencia)) ??
        Projetos.FirstOrDefault(p => p.Nome.Equals(referencia, StringComparison.OrdinalIgnoreCase));

    // linhas já criadas, por grupo e pasta: a mesma linha volta igual e a lista não perde a seleção
    private readonly Dictionary<string, LinhaDaArvore> _cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly string[] CoresDasBases = { "#2F7BE8", "#8B5CF6", "#E07B00" };

    /// <summary>
    /// Monta a árvore do modo à vista: a dos projetos ou a das conversas. Troca só o que
    /// mudou: a lista mantém a rolagem e a linha escolhida.
    /// </summary>
    private void Remontar()
    {
        var novas = ModoSessoes ? LinhasDasSessoes() : LinhasDosProjetos();

        for (var i = 0; i < novas.Count; i++)
        {
            if (i < Linhas.Count && ReferenceEquals(Linhas[i], novas[i])) continue;
            var j = Linhas.IndexOf(novas[i]);
            if (j > i && ReferenceEquals(novas[i], LinhaSelecionada))
            {
                // a linha escolhida não sai do lugar: o Move vira tirar e pôr para a lista, que
                // solta a seleção e recria a linha. No arraste dos favoritos era a cada troca de
                // lugar, e a lista piscava. As que estão no caminho é que descem
                for (var k = i; k < j; k++) Linhas.Move(i, j);
            }
            else if (j > i) Linhas.Move(j, i);
            else Linhas.Insert(i, novas[i]);
        }
        while (Linhas.Count > novas.Count) Linhas.RemoveAt(Linhas.Count - 1);

        MarcarLinha();
    }

    /// <summary>O título do grupo, o mesmo a cada montagem, com a contagem e se está recolhido.</summary>
    private GrupoDaArvore TituloDoGrupo(string id, string titulo, string cor, int contagem, bool sempreAberto = false,
        int nivel = 0)
    {
        var g = (GrupoDaArvore)(_cache.TryGetValue("g|" + id, out var achado)
            ? achado
            : _cache["g|" + id] = new GrupoDaArvore(this, id));
        g.Titulo = titulo;
        g.Pintar(cor);
        g.Contagem = contagem;
        g.Nivel = nivel;
        g.Recolhido = !sempreAberto && EstaRecolhido(id);
        return g;
    }

    /// <summary>
    /// A árvore do dashboard do cia: Favoritos, Recentes, os grupos do usuário e uma pasta por
    /// base, com o que não foi para um grupo. Ocultos ficam num grupo só deles, no fim. Com
    /// filtro, só os que batem, ocultos também: procurar pelo nome é pedir para ver.
    /// </summary>
    private List<LinhaDaArvore> LinhasDosProjetos()
    {
        var novas = new List<LinhaDaArvore>();
        var agora = DateTime.Now;

        LinhaDoProjeto Linha(string id, ProjetoViewModel p, string extra, int nivel)
        {
            var chave = "p|" + id + "|" + p.Pasta;
            var l = (LinhaDoProjeto)(_cache.TryGetValue(chave, out var existente)
                ? existente
                : _cache[chave] = new LinhaDoProjeto(this, p, id));
            l.Extra = extra;
            l.Nivel = nivel;
            l.TemSeta = l.Aberta = false;
            novas.Add(l);
            return l;
        }

        void Acrescentar(string id, IEnumerable<(ProjetoViewModel P, string Extra)> itens, int nivel)
        {
            foreach (var (p, extra) in itens) Linha(id, p, extra, nivel);
        }

        void Fixo(string id, string titulo, string cor, IEnumerable<(ProjetoViewModel P, string Extra)> itens,
            bool sempreAberto = false)
        {
            if (Escondido(id)) return;
            var lista = itens.ToList();
            var g = TituloDoGrupo(id, titulo, cor, lista.Count, sempreAberto);
            novas.Add(g);
            if (!g.Recolhido) Acrescentar(id, lista, 0);
        }

        // onde ele está: a base, ou a pasta de cima quando ele está mais para dentro (Tools)
        static string Lugar(ProjetoViewModel p) => Path.GetFileName(Path.GetDirectoryName(p.Pasta)) ?? "";

        if (Filtro.Trim() is { Length: > 0 } termo)
        {
            Fixo(GrupoResultados, "Resultados", "#2F7BE8", Projetos
                    .Where(p => p.Nome.Contains(termo, StringComparison.CurrentCultureIgnoreCase))
                    .OrderBy(p => !p.Nome.StartsWith(termo, StringComparison.CurrentCultureIgnoreCase)) // estável: o resto fica na ordem das bases
                    .Select(p => (p, Lugar(p))),
                sempreAberto: true);
            return novas;
        }

        var ocultos = _workspace.Ocultos.ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Visivel(ProjetoViewModel p) => !ocultos.Contains(p.Pasta);

        // todos numerados, como o [n] do cia; o Ctrl+número alcança só os nove primeiros, e o
        // oculto guarda o número dele. Sem nenhum à vista o grupo não aparece, como as Favoritas
        var favoritos = _favoritos.Select((p, i) => (p, (i + 1).ToString())).Where(x => Visivel(x.p)).ToList();
        if (favoritos.Count > 0) Fixo(GrupoFavoritos, "Favoritos", "#B08500", favoritos);

        Fixo(GrupoRecentes, "Recentes", "#0E9384", _estado.Recentes
            .Select(r => (P: Achar(r.Referencia), R: r))
            .Where(x => x.P is not null && Visivel(x.P))
            .DistinctBy(x => x.P)
            .Take(8)
            .Select(x => (x.P!, string.Join(" ", new[]
            {
                x.R.Quando is { } q ? Cia.Quando(q, agora) : "",
                x.R.Pedido.Length > 0 ? "#" + x.R.Pedido : "",
            }.Where(t => t.Length > 0)))));

        var todos = GruposDosProjetos();
        var porGrupo = ProjetosPorGrupo(todos, Visivel);
        var emGrupo = porGrupo.Where(g => !EhBase(g.Key)).SelectMany(g => g.Value).ToHashSet();
        var porPai = Projetos.ToLookup(p => Path.GetDirectoryName(p.Pasta) ?? "", Chaves);

        // a pasta sem tipo abre como no Explorer: o que ela tem dentro vem embaixo, um nível
        // adiante, menos o que foi para um grupo ou para Ocultos
        void ComODeDentro(string id, ProjetoViewModel p, int nivel)
        {
            var l = Linha(id, p, "", nivel);
            l.TemSeta = p.TemPastas;
            l.Aberta = l.TemSeta && PastaAberta(p.Pasta);
            if (!l.Aberta) return;
            foreach (var dentro in porPai[p.Pasta].Where(d => Visivel(d) && !emGrupo.Contains(d))
                         .OrderBy(d => d.Nome, StringComparer.CurrentCultureIgnoreCase))
                ComODeDentro(id, dentro, nivel + 1);
        }

        // o grupo, os subgrupos e os projetos que estão direto nele, como no GRepos. A
        // contagem é de tudo abaixo; recolhido, esconde tudo abaixo
        void Desenhar(Grupo g, int nivel)
        {
            if (Escondido(g.Id)) return;
            var total = AVistaAbaixo(todos, g.Id).Sum(id => porGrupo.GetValueOrDefault(id)?.Count ?? 0);
            var titulo = TituloDoGrupo(g.Id, g.Nome, g.Cor, total, nivel: nivel);
            novas.Add(titulo);
            if (titulo.Recolhido) return;

            foreach (var filho in GrupoArvore.Filhos(todos, g.Id)) Desenhar(filho, nivel + 1);
            foreach (var p in porGrupo[g.Id]) ComODeDentro(g.Id, p, nivel);
        }

        // os grupos do usuário são a parte arrumada: ficam acima das bases
        foreach (var g in GrupoArvore.Filhos(todos, null).Where(g => !EhBase(g.Id))) Desenhar(g, 0);
        foreach (var b in _workspace.Bases.Where(b => !string.IsNullOrWhiteSpace(b)).Select(IdDaBase).Distinct())
            Desenhar(todos.First(g => g.Id == b), 0);

        var escondidos = Projetos.Where(p => !Visivel(p)).Select(p => (p, Lugar(p))).ToList();
        if (escondidos.Count > 0) Fixo(GrupoOcultos, "Ocultos", "#6B7280", escondidos);

        return novas;
    }

    private static string IdDaBase(string b) => "base:" + b.Trim().TrimEnd('\\', '/');

    private static bool EhBase(string id) => id.StartsWith("base:", StringComparison.Ordinal);

    private bool EstaRecolhido(string id) =>
        (_workspace.Recolhidos ?? RecolhidosPadrao()).Contains(id, StringComparer.OrdinalIgnoreCase);

    // como no cia: Recentes e as bases abrem recolhidos
    private List<string> RecolhidosPadrao() =>
        new[] { GrupoRecentes }.Concat(_workspace.Bases.Where(b => !string.IsNullOrWhiteSpace(b)).Select(IdDaBase)).ToList();

    /// <summary>O clique no título do grupo: recolhe ou abre, e lembra.</summary>
    public void AlternarGrupo(GrupoDaArvore g)
    {
        if (g.Id == GrupoResultados) return;

        var lista = _workspace.Recolhidos ??= RecolhidosPadrao();
        if (lista.RemoveAll(i => i.Equals(g.Id, StringComparison.OrdinalIgnoreCase)) == 0) lista.Add(g.Id);
        Salvar();
        Remontar();
    }

    /// <summary>
    /// A linha do projeto à vista fica marcada na árvore: a primeira em que ele aparece. Em
    /// grupo recolhido não há linha, e a árvore fica sem marca.
    /// </summary>
    private void MarcarLinha()
    {
        // no modo Sessões a marca é da conversa à vista, na primeira linha em que ela aparece
        if (ModoSessoes)
        {
            LinhaSelecionada = SessaoAVista is not { } s ? null
                : Linhas.Contains(s) ? s
                : Linhas.OfType<LinhaDaSessao>().FirstOrDefault(l => l.Sessao.Id == s.Sessao.Id);
            return;
        }

        if (LinhaSelecionada is LinhaDoProjeto atual && atual.Projeto == Selecionado && Linhas.Contains(atual)) return;
        LinhaSelecionada = Selecionado is null
            ? null
            : Linhas.OfType<LinhaDoProjeto>().FirstOrDefault(l => l.Projeto == Selecionado);
    }

    /// <summary>O Enter no filtro: vai para o primeiro projeto (ou a primeira conversa) da lista.</summary>
    public void EscolherPrimeiro()
    {
        if (ModoSessoes)
        {
            if (Linhas.OfType<LinhaDaSessao>().FirstOrDefault() is { } s) SessaoAVista = s;
        }
        else if (Linhas.OfType<LinhaDoProjeto>().FirstOrDefault() is { } l) Selecionado = l.Projeto;
    }

    public void AlternarFavorito(ProjetoViewModel p)
    {
        var lista = _favoritos.ToList();
        if (!lista.Remove(p))
        {
            // o primeiro faz o grupo aparecer: recolhido, o favorito não ficaria à vista
            if (lista.Count == 0) _workspace.Recolhidos?.RemoveAll(i => Chaves.Equals(i, GrupoFavoritos));
            lista.Add(p);
        }
        GravarFavoritos(lista);
    }

    /// <summary>O projeto solto nos Favoritos: entra ao lado de <paramref name="vizinho"/>, ou no fim.</summary>
    private void Favoritar(ProjetoViewModel p, ProjetoViewModel? vizinho, bool depois)
    {
        var lista = _favoritos.ToList();
        var i = vizinho is null ? -1 : lista.IndexOf(vizinho);
        lista.Insert(i < 0 ? lista.Count : depois ? i + 1 : i, p);
        GravarFavoritos(lista);
    }

    /// <summary>Sobe ou desce o favorito uma posição: é a ordem do Ctrl+número e do dashboard do cia.</summary>
    public void MoverFavorito(ProjetoViewModel p, int passo)
    {
        var lista = _favoritos.ToList();
        var de = lista.IndexOf(p);
        var para = de + passo;
        if (de < 0 || para < 0 || para >= lista.Count) return;
        (lista[de], lista[para]) = (lista[para], lista[de]);
        GravarFavoritos(lista);
    }

    // um favorito está sendo arrastado e já mudou de lugar: a ordem nova falta gravar
    private bool _arrastado;

    /// <summary>
    /// O favorito arrastado na árvore passou por cima de outro: toma o lugar dele, e a linha
    /// acompanha o mouse. A ordem só vai para o estado do cia ao soltar.
    /// </summary>
    public void ArrastarFavorito(ProjetoViewModel p, ProjetoViewModel alvo)
    {
        var de = _favoritos.IndexOf(p);
        var para = _favoritos.IndexOf(alvo);
        if (de < 0 || para < 0 || de == para) return;

        _favoritos.RemoveAt(de);
        _favoritos.Insert(para, p);
        _arrastado = true;
        Remontar();
    }

    /// <summary>Soltou o favorito arrastado: a ordem nova vale para o Ctrl+número e para o cia.</summary>
    public void SoltarFavorito()
    {
        if (!_arrastado) return;
        _arrastado = false;
        GravarFavoritos(_favoritos.ToList());
    }

    /// <summary>O favorito arrastado foi solto em outro lugar: a ordem volta a ser a gravada.</summary>
    public void DesfazerFavorito()
    {
        if (!_arrastado) return;
        _arrastado = false;
        CarregarEstado();
        Remontar();
    }

    private void GravarFavoritos(List<ProjetoViewModel> lista)
    {
        // favorito que não é projeto daqui (base que esta máquina não tem) continua no arquivo
        var soltos = _estado.Favoritos.Where(f => Achar(f) is null);
        try
        {
            Cia.GravarFavoritos(_workspace.EstadoDoCia, lista.Select(p => p.Pasta).Concat(soltos));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Aviso = "Não foi possível gravar os favoritos: " + ex.Message;
            return;
        }
        CarregarEstado();
        Remontar();
    }

    // ------------------------------------------------------------ vigias

    private readonly DispatcherTimer _releitura;
    private bool _relerProjetos;
    private readonly List<FileSystemWatcher> _vigias = new();

    /// <summary>
    /// O cia grava os recentes ao abrir um projeto (aqui ou no Windows Terminal), e pasta
    /// nova aparece na base: a árvore acompanha sem reabrir o app.
    /// </summary>
    private void Vigiar()
    {
        void Novo(string pasta, string filtro, NotifyFilters mudancas, bool projetos)
        {
            try
            {
                var vigia = new FileSystemWatcher(pasta, filtro) { NotifyFilter = mudancas };
                vigia.Changed += (_, _) => _ui.Post(() => Agendar(projetos));
                vigia.Created += (_, _) => _ui.Post(() => Agendar(projetos));
                vigia.Deleted += (_, _) => _ui.Post(() => Agendar(projetos));
                vigia.Renamed += (_, _) => _ui.Post(() => Agendar(projetos));
                vigia.EnableRaisingEvents = true;
                _vigias.Add(vigia);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException)
            {
                // pasta que não existe nesta máquina: nada a vigiar
            }
        }

        // o estado do cia e o do cl (as conversas favoritas): cada um grava o seu
        foreach (var estado in new[] { _workspace.EstadoDoCia, _workspace.EstadoDoCl })
            if (Path.GetDirectoryName(estado) is { Length: > 0 } dir)
                Novo(dir, Path.GetFileName(estado),
                    NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size, projetos: false);
        foreach (var b in _workspace.Bases.Where(b => !string.IsNullOrWhiteSpace(b)))
            Novo(b.Trim(), "*", NotifyFilters.DirectoryName, projetos: true);
    }

    // o cia grava o arquivo em mais de um passo: espera o último antes de ler
    private void Agendar(bool projetos)
    {
        _relerProjetos |= projetos;
        _releitura.Stop();
        _releitura.Start();
    }

    // arrastando na árvore: a releitura espera soltar. Relida no meio, a ordem dos favoritos
    // voltava à gravada e, no passo seguinte do arraste, ia de novo para onde estava o mouse
    private bool _arrastando, _relerAoSoltar;

    /// <summary>Um arraste na árvore está em curso (quem diz é a <c>ArrasteNaArvore</c>).</summary>
    public bool Arrastando
    {
        get => _arrastando;
        set
        {
            _arrastando = value;
            if (value || !_relerAoSoltar) return;
            _relerAoSoltar = false;
            Reler();
        }
    }

    internal void Reler()
    {
        _releitura.Stop();
        if (_arrastando)
        {
            _relerAoSoltar = true;
            return;
        }
        if (_relerProjetos) CarregarProjetos();
        _relerProjetos = false;
        CarregarEstado();
        CarregarFavoritas();
        Remontar();
        if (Projetos.Count == 0 || Selecionado is null) AtualizarAviso();
    }

    // ------------------------------------------------------------ code review

    private readonly RevisoesDoClaude _revisoes = new();
    private readonly DispatcherTimer _vigiaDasRevisoes;
    private bool _lendoRevisoes;

    /// <summary>Leitura em curso: a que for pedida agora volta sem ler. O teste espera ela sair.</summary>
    internal bool LendoRevisoes => _lendoRevisoes || _lendoMarcas;

    /// <summary>
    /// O /code-review de cada aba, fora da tela: vale também o digitado direto no terminal, que
    /// o GTerm não vê passar. Só a conversa da aba é olhada, e quase sempre não há nada.
    /// </summary>
    internal async Task LerRevisoesAsync()
    {
        if (_lendoRevisoes) return;

        var abas = Abertos.Where(p => p.Sessao?.Pid is not null).Select(p => (Projeto: p, Pid: p.Sessao!.Pid!.Value)).ToList();
        if (abas.Count == 0) return;

        _lendoRevisoes = true;
        try
        {
            var conta = ClaudeHooks.PastaDaConta(_workspace.ContaDasSessoes);
            var agora = DateTime.Now;
            var lidas = await Task.Run(() => abas.Select(a => _revisoes.Ultima(conta, a.Pid, a.Projeto.Pasta, agora)).ToList());

            // enquanto lia, a aba pode ter sido encerrada
            var terminou = false;
            for (var i = 0; i < abas.Count; i++)
            {
                if (abas[i].Projeto.Sessao?.Pid != abas[i].Pid) continue;
                terminou |= abas[i].Projeto.RevisaoRodando && lidas[i]?.Estado == EstadoDaRevisao.Concluida;
                abas[i].Projeto.Revisao = lidas[i];
            }

            // a marca do projeto aparece na hora, sem esperar a próxima volta
            if (terminou) _ = LerRevisoesDosProjetosAsync();
        }
        finally
        {
            _lendoRevisoes = false;
        }
    }

    private bool _lendoMarcas;

    /// <summary>
    /// O último code review de cada projeto, para as marcas da árvore. Só olha arquivos,
    /// sem subir o git: são dezenas de projetos, e quase todos sem revisão nenhuma.
    /// </summary>
    internal async Task LerRevisoesDosProjetosAsync()
    {
        if (_lendoMarcas) return;
        _lendoMarcas = true;
        try
        {
            var conta = ClaudeHooks.PastaDaConta(_workspace.ContaDasSessoes);
            var projetos = Projetos.ToList();
            var lidas = await Task.Run(() => projetos.Select(p => _revisoes.UltimaDoProjeto(conta, p.Pasta)).ToList());
            for (var i = 0; i < projetos.Count; i++) projetos[i].MostrarRevisao(lidas[i]);
        }
        finally
        {
            _lendoMarcas = false;
        }
    }

    // ------------------------------------------------------------ atenção

    /// <summary>A janela está na frente, com o teclado. Quem informa é a própria janela.</summary>
    public bool JanelaAtiva
    {
        get => _janelaAtiva;
        set
        {
            _janelaAtiva = value;
            Visto();
        }
    }
    private bool _janelaAtiva = true;

    /// <summary>Um projeto fora da vista passou a pedir atenção: a janela pisca na barra de tarefas.</summary>
    public event Action? PedirAtencao;

    /// <summary>O título da janela conta os projetos à espera: aparece na barra de tarefas e no Alt+Tab.</summary>
    public string Titulo => Projetos.Count(p => p.PedeAtencao) switch
    {
        0 => "GTerm",
        1 => "GTerm — " + Projetos.First(p => p.PedeAtencao).Nome + " espera por você",
        var n => $"GTerm — {n} projetos esperam por você",
    };

    /// <summary>
    /// O estado do terminal de um projeto mudou. Terminou ou parou para perguntar sem
    /// ninguém olhando (outro projeto selecionado, ou a janela atrás de outra): marca o
    /// projeto e chama. Voltou a rodar: não há mais o que ver.
    /// </summary>
    public void EstadoMudou(ProjetoViewModel p)
    {
        if (p.Sessao?.ChamaAtencao != true)
            p.PedeAtencao = false;
        else if (_workspace.AvisarAtencao && !p.PedeAtencao && !(JanelaAtiva && ProjetoAVista == p))
        {
            p.PedeAtencao = true;
            PedirAtencao?.Invoke();
        }

        OnPropertyChanged(nameof(Titulo));
    }

    // o projeto à vista, com a janela na frente, está sendo visto
    private void Visto()
    {
        if (!JanelaAtiva || ProjetoAVista is not { PedeAtencao: true } p) return;
        p.PedeAtencao = false;
        OnPropertyChanged(nameof(Titulo));
    }

    /// <summary>A cor escolhida na paleta da aba: vale na hora e fica gravada.</summary>
    public void MudarCor(ProjetoViewModel p, string hex)
    {
        if (GroupPalette.Normalizar(hex) is not { } cor) return;
        p.CorHex = cor;
        p.Projeto.Cor = cor;
        Guardar(p);
        Salvar();
    }

    /// <summary>
    /// Os hooks do Claude guardam o caminho do executável que os instalou. Na abertura de
    /// uma versão publicada, as contas onde eles apontam para outro lugar (o app mudou de
    /// pasta, ou foram instalados por um build de teste) passam a apontar para este. Build
    /// local não corrige sozinho: tomaria os hooks do GTerm instalado a cada teste.
    /// </summary>
    public IReadOnlyList<string> CorrigirHooks()
    {
        if (Atualizador.VersaoEmUso.Length == 0 || Environment.ProcessPath is not { Length: > 0 } exe)
            return Array.Empty<string>();

        return ClaudeHooks.Corrigir(ClaudeHooks.Contas(Array.Empty<string>()), exe);
    }

    // ------------------------------------------------------------ terminais

    /// <summary>
    /// Só o terminal e o painel do projeto selecionado ficam à vista, e a aba dele na frente.
    /// Com uma conversa do modo Sessões à vista, nenhum.
    /// </summary>
    private void Mostrar()
    {
        var p = ProjetoAVista;
        foreach (var aberto in Abertos) aberto.AVista = aberto == p;
        foreach (var s in Sessoes) s.Ativa = s == p?.Sessao;
        foreach (var s in Paineis) s.Ativa = s == p?.PainelSessao;
        foreach (var s in Auxiliares) s.Ativa = s == p?.AuxiliarSessao;
        OnPropertyChanged(nameof(PainelVisivel));
        OnPropertyChanged(nameof(AuxiliarVisivel));
        OnPropertyChanged(nameof(PodeAuxiliar));
        // o botão Notas do cabeçalho só aparece com nota no GNotas, e ela muda fora daqui
        if (AbaAtiva is { } aba) _ = LerNotaAsync(aba);
        OnPropertyChanged(nameof(AbaAtiva));
        OnPropertyChanged(nameof(TemAbaAtiva));
        AcompanharConsumo();
        AcompanharAgentes();
    }

    /// <summary>Abre o Claude no terminal do projeto se ainda não houver um.</summary>
    /// <param name="modo">-Novo, -Limpo, -Pr, -Continuar ou o número do pedido; null abre como o cia.</param>
    private void Abrir(ProjetoViewModel p, string? modo = null)
    {
        if (p.Sessao is null)
        {
            // o modo pedido aqui vale uma vez. O Enter depois de sair do Claude continua a sessão
            // que estava ali, grande ou não: é o que o aviso do terminal promete. A subida é a
            // hora da máquina, a mesma que o Claude põe no arquivo da sessão
            var primeira = true;
            var subida = DateTime.MinValue;
            string? retomada = null;
            var sessao = new TerminalSessao(() =>
            {
                var daVez = primeira
                    ? modo
                    : Cia.ModoDoEnter(UltimaSessaoDe(p, medirContexto: false), subida, retomada);
                primeira = false;
                subida = DateTime.Now;
                return ArranqueDoClaude(p, daVez, out retomada);
            });
            try
            {
                sessao.Iniciar(esperarTela: true);
            }
            catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
            {
                sessao.Dispose();
                Aviso = ex.Message;
                return;
            }

            p.Sessao = sessao;
            Sessoes.Add(sessao);
            Abertos.Add(p);

            // um terminal que não está à vista não se mede, e o shell dele espera a medida
            // para subir: pega a de quem já foi medido, e passa adiante a sua quando tiver
            sessao.Mediu += (colunas, linhas) =>
            {
                foreach (var s in Sessoes) s.Medir(colunas, linhas);
            };
            if (_medida is { } m) sessao.Medir(m.Colunas, m.Linhas);
            sessao.Mediu += (colunas, linhas) => _medida = (colunas, linhas);
        }

        if (p.Projeto.Painel) AbrirPainel(p);
        if (p.Projeto.Auxiliar) AbrirAuxiliar(p);
        if (Selecionado == p) Aviso = null;
    }

    // colunas e linhas da área dos terminais dos projetos, da última vez que um foi medido
    private (int Colunas, int Linhas)? _medida;

    /// <summary>
    /// O Claude como o cia o abriria (<see cref="Cia.Decidir"/>), direto, sem shell, e o
    /// recente gravado no estado do cia, como ele grava. Roda a cada subida: o Enter depois
    /// de sair do Claude procura de novo a sessão a retomar.
    /// </summary>
    /// <param name="retomada">O id da sessão que ele sobe retomando; null numa sessão nova.</param>
    private Arranque ArranqueDoClaude(ProjetoViewModel p, string? modo, out string? retomada)
    {
        retomada = null;
        var claude = _workspace.Claude is { Length: > 0 } proprio ? proprio
            : Cia.Executavel() is { } exe ? "\"" + exe + "\""
            : throw new FileNotFoundException(
                @"Claude Code não encontrado: o claude.exe não está no PATH nem em %USERPROFILE%\.local\bin.");

        // isto roda na thread da tela: o contexto só é medido para quem decide por ele. O
        // Continuar retoma de qualquer tamanho, e medir era ler até 4 MB para jogar fora
        var agora = Relogio();
        var abertura = Cia.Decidir(modo, p.EhDaBmsoft, () => UltimaSessaoDe(p, medirContexto: modo is null), agora);
        retomada = abertura.Retomada;

        if (Directory.Exists(p.Pasta))
        {
            try
            {
                Cia.RegistrarRecente(_workspace.EstadoDoCia, p.Pasta, abertura.Pedido, abertura.Modo, agora);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // o recente é conveniência: o Claude abre do mesmo jeito
            }
        }

        // o Claude que sobe antes do horário limite sabe dele. Depois, quem mandou abrir foi o usuário
        var argumentos = abertura.Argumentos;
        if (HorarioLimite is { } h && agora < agora.Date + h.ToTimeSpan())
            argumentos = (argumentos + $" --append-system-prompt \"{InstrucaoDoHorario(h)}\"").TrimStart();
        return Arranque.DoClaude(p.Projeto, claude, argumentos);
    }

    private void AbrirAuxiliar(ProjetoViewModel p)
    {
        if (p.AuxiliarSessao is not null) return;

        var auxiliar = new TerminalSessao(() => Arranque.DoAuxiliar(p.Projeto));
        try
        {
            auxiliar.Iniciar(esperarTela: true);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            auxiliar.Dispose(); // sem a pasta não há terminal; o aviso do principal já diz o porquê
            return;
        }

        p.AuxiliarSessao = auxiliar;
        Auxiliares.Add(auxiliar);
    }

    private void FecharAuxiliar(ProjetoViewModel p)
    {
        if (p.AuxiliarSessao is not { } auxiliar) return;
        Auxiliares.Remove(auxiliar);
        p.AuxiliarSessao = null;
        auxiliar.Dispose();
    }

    private void AbrirPainel(ProjetoViewModel p)
    {
        if (!TemPainel || p.PainelSessao is not null) return;

        var painel = new TerminalSessao(() => Arranque.DoPainel(p.Projeto, _workspace.PainelComando));
        try
        {
            painel.Iniciar(esperarTela: true);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            painel.Dispose(); // sem a pasta não há painel; o aviso do terminal já diz o porquê
            return;
        }

        p.PainelSessao = painel;
        Paineis.Add(painel);
    }

    private void FecharPainel(ProjetoViewModel p)
    {
        if (p.PainelSessao is not { } painel) return;
        Paineis.Remove(painel);
        p.PainelSessao = null;
        painel.Dispose();
    }

    private void Fechar(ProjetoViewModel p)
    {
        FecharPainel(p);
        FecharAuxiliar(p);
        if (p.Sessao is not { } sessao) return;
        Sessoes.Remove(sessao);
        p.Sessao = null;
        p.Revisao = null;
        sessao.Dispose();
        p.PedeAtencao = false;
        p.AVista = false;
        Abertos.Remove(p);
        OnPropertyChanged(nameof(Titulo));
        OnPropertyChanged(nameof(MostrarParado));
        if (ModoSessoes) _ = CarregarSessoesAsync(); // a conversa dele deixou de estar aberta
    }

    private void AtualizarAviso() => Aviso =
        SessaoAVista is not null ? null
        : Projetos.Count == 0
            ? (_workspace.Bases.Count == 0
                ? "Nenhuma pasta de projetos configurada."
                : "Nenhum projeto nas pastas do cia: " + string.Join(", ", _workspace.Bases) + ".")
        : Selecionado is null ? "Escolha um projeto na árvore."
        : null;

    private void Salvar() => WorkspaceStore.Save(_workspace);

    [RelayCommand]
    private async Task AbrirPreferencias()
    {
        var contas = ClaudeHooks.Contas(Array.Empty<string>());
        var novas = await _dialogos.PreferenciasAsync(
            new Preferencias(_workspace.Fonte ?? "", _workspace.TamanhoDaFonte, _workspace.PainelComando ?? "",
                _workspace.AvisarAtencao, _workspace.HorarioLimite ?? ""),
            contas);
        if (novas is null) return;

        _workspace.Fonte = novas.Fonte.Trim();
        _workspace.TamanhoDaFonte = Math.Clamp(novas.Tamanho, 8, 32);
        _workspace.PainelComando = novas.PainelComando.Trim();
        _workspace.AvisarAtencao = novas.Avisar;
        _workspace.HorarioLimite = Horario(novas.Horario) is { } h ? Hora(h) : "";
        Salvar();
        OnPropertyChanged(nameof(Fonte));
        OnPropertyChanged(nameof(TamanhoDaFonte));
        OnPropertyChanged(nameof(TamanhoEmPixels));
        OnPropertyChanged(nameof(TemPainel));
    }

    /// <summary>
    /// Ctrl+= e Ctrl+- (e Ctrl+roda do mouse) mudam a fonte dos terminais um ponto, Ctrl+0 volta
    /// ao padrão, como no Windows Terminal. É o mesmo tamanho das Preferências, e fica gravado: os
    /// terminais dos projetos emprestam a medida uns aos outros, e não podem ter tamanhos diferentes.
    /// </summary>
    public void MudarFonte(int passo)
    {
        var novo = passo == 0 ? Workspace.TamanhoPadrao : Math.Clamp(_workspace.TamanhoDaFonte + passo, 8, 32);
        if (novo == _workspace.TamanhoDaFonte) return;

        _workspace.TamanhoDaFonte = novo;
        Salvar();
        OnPropertyChanged(nameof(TamanhoDaFonte));
        OnPropertyChanged(nameof(TamanhoEmPixels));
    }

    /// <summary>Abre ou fecha o painel lateral do projeto selecionado, e lembra a escolha.</summary>
    [RelayCommand]
    private void AlternarPainel()
    {
        if (Selecionado is not { } p) return;

        p.Projeto.Painel = p.PainelSessao is null;
        Guardar(p);
        Salvar();
        if (p.Projeto.Painel) AbrirPainel(p);
        else FecharPainel(p);
        Mostrar();
    }

    /// <summary>
    /// Abre ou esconde o segundo terminal do projeto selecionado, e lembra a escolha. Ele
    /// só aparece com o terminal do projeto iniciado, e é encerrado junto com ele.
    /// </summary>
    [RelayCommand]
    private async Task AlternarAuxiliar()
    {
        if (Selecionado is not { Sessao: not null } p) return;

        if (p.AuxiliarSessao is { Encerrada: false } &&
            !await _dialogos.ConfirmAsync("Fechar o segundo terminal",
                $"Fechar o segundo terminal de “{p.Nome}”? O que estiver rodando nele será interrompido."))
            return;

        p.Projeto.Auxiliar = p.AuxiliarSessao is null;
        Guardar(p);
        Salvar();
        if (p.Projeto.Auxiliar) AbrirAuxiliar(p);
        else FecharAuxiliar(p);
        Mostrar();
    }

    /// <summary>O segundo terminal fica ao lado do principal, e não embaixo. Vale para a janela.</summary>
    public bool AuxiliarAoLado => _workspace.AuxiliarAoLado;

    // o botão diz para onde o segundo terminal vai
    public string GlifoDeVirarAuxiliar => AuxiliarAoLado ? Glifos.Embaixo : Glifos.AoLado;
    public string DicaDeVirarAuxiliar => AuxiliarAoLado
        ? "Pôr o segundo terminal embaixo do principal. O divisor entre os dois arrasta"
        : "Pôr o segundo terminal ao lado do principal. O divisor entre os dois arrasta";

    [RelayCommand]
    private void VirarAuxiliar()
    {
        _workspace.AuxiliarAoLado = !_workspace.AuxiliarAoLado;
        Salvar();
        OnPropertyChanged(nameof(AuxiliarAoLado));
        OnPropertyChanged(nameof(GlifoDeVirarAuxiliar));
        OnPropertyChanged(nameof(DicaDeVirarAuxiliar));
    }

    /// <summary>
    /// A parte da área dos terminais que é do segundo, na altura ou na largura: o divisor entre os
    /// dois. Vem do workspace, que se edita à mão: fora da faixa, o mais perto dela.
    /// </summary>
    public double ParteDoAuxiliar
    {
        get => double.IsFinite(_workspace.ParteDoAuxiliar) ? Math.Clamp(_workspace.ParteDoAuxiliar, 0.1, 0.9) : 0.3;
        set
        {
            _workspace.ParteDoAuxiliar = Math.Clamp(value, 0.1, 0.9);
            Salvar();
        }
    }

    /// <summary>Ctrl+1 a Ctrl+9: o favorito naquela posição, como o [n] do cia.</summary>
    public void SelecionarPorNumero(int numero)
    {
        if (_favoritos.ElementAtOrDefault(numero - 1) is { } p) Ver(p);
    }

    /// <summary>
    /// Há outra aba para onde ir: mais de uma aberta, ou uma só que não é a que está à vista. Sem
    /// isso o Ctrl+seta não tem o que fazer aqui e segue para o terminal, onde pula palavra.
    /// </summary>
    public bool PodeTrocarDeAba => Abertos.Count > 1 || Abertos.Count == 1 && ProjetoAVista != Abertos[0];

    /// <summary>Ctrl+Tab e Ctrl+Shift+Tab, e Ctrl+→ e Ctrl+←: dá a volta nas abas.</summary>
    public void SelecionarVizinho(int passo)
    {
        if (Abertos.Count == 0) return;

        var atual = ProjetoAVista is null ? -1 : Abertos.IndexOf(ProjetoAVista);
        Ver(atual < 0
            ? (passo > 0 ? Abertos[0] : Abertos[^1])
            : Abertos[((atual + passo) % Abertos.Count + Abertos.Count) % Abertos.Count]);
    }

    /// <summary>
    /// O ▶ da linha, o Enter e o duplo clique na árvore, e o botão principal do quadro: abre o
    /// Claude num projeto sem terminal; no que já tem, só o traz para a frente. Primeiro vem a
    /// nota do GNotas: com o que fazer, abre na /gnotas; sem nada, como o cia abriria.
    /// </summary>
    public async Task IniciarAsync(ProjetoViewModel p)
    {
        if (p.Sessao is null)
        {
            // relida agora: o projeto pode nunca ter estado à vista, e o GNotas grava nela a
            // qualquer hora
            await LerNotaAsync(p);
            // um segundo clique, enquanto a nota era lida, já abriu
            if (p.Sessao is null)
            {
                await AbrirAsync(p, p.AbreNasNotas ? Cia.ModoNotas : null);
                return;
            }
        }
        Selecionado = p;
    }

    /// <summary>
    /// Abre o Claude no projeto, direto no terminal, como o cia abriria. Com um Claude já
    /// aberto ali, só depois de confirmar: ele é encerrado e outro sobe no lugar.
    /// </summary>
    /// <param name="modo">
    /// -Novo, -Limpo, -Pr, o número do pedido ou uma conversa (<see cref="Cia.ModoConversa"/>);
    /// null retoma a última sessão.
    /// </param>
    /// <returns>Falso quando o usuário desistiu, ou outro comando já cuidou do terminal.</returns>
    public async Task<bool> AbrirAsync(ProjetoViewModel p, string? modo = null)
    {
        // continuar sem sessão nenhuma é abrir como o cia abriria (Cia.Decidir): a pergunta não
        // promete uma sessão que não existe
        if (p.Vivo && modo == Cia.ModoContinuar &&
            await Task.Run(() => UltimaSessaoDe(p, medirContexto: false)) is null)
            modo = null;

        if (p.Vivo && !await _dialogos.ConfirmAsync("Abrir o Claude de outro jeito",
                $"O Claude de “{p.Nome}” está aberto. Ele sai pelo /exit e é aberto de novo{Descrever(modo)}, " +
                "e o que estiver rodando nele será interrompido."))
            return false;

        if (!await SairDoClaudeAsync(p)) return false;
        Fechar(p);
        Iniciar(p, modo);
        return true;
    }

    /// <summary>O tempo que o Claude tem para sair pelo /exit antes de ser encerrado à força.</summary>
    internal TimeSpan PrazoDaSaida { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Antes de fechar o terminal, o Claude sai pelo /exit, como no terminal: termina a
    /// sessão do jeito dele (os hooks de fim de sessão rodam). Não saindo no prazo, o
    /// Fechar encerra o processo. Falso quando, enquanto ele saía, outro comando já cuidou
    /// do terminal: aí não há mais o que fechar.
    /// </summary>
    private async Task<bool> SairDoClaudeAsync(ProjetoViewModel p)
    {
        if (p.Sessao is not { Encerrada: false } sessao) return true;
        await sessao.SairAsync("/exit", PrazoDaSaida);
        return p.Sessao == sessao;
    }

    private static string Descrever(string? modo) => modo switch
    {
        null => " como o cia abriria",
        Cia.ModoContinuar => ", continuando a última sessão",
        "-Novo" => " numa sessão nova",
        "-Limpo" => " sem skill",
        "-Pr" => " no pull request",
        Cia.ModoNotas => " no que falta no GNotas",
        _ when modo.StartsWith(Cia.ModoConversa, StringComparison.Ordinal) => " na conversa escolhida",
        _ => " no pedido " + modo,
    };

    public async Task AbrirPedidoAsync(ProjetoViewModel p)
    {
        var pedido = (await _dialogos.PromptAsync("Pedido do Mantis", "Número do pedido"))?.Trim();
        if (string.IsNullOrEmpty(pedido)) return;

        // vai para a linha de comando do shell: só número, nada que ele possa interpretar
        if (!pedido.All(char.IsAsciiDigit))
        {
            Aviso = "Número de pedido inválido: " + pedido;
            return;
        }

        await AbrirAsync(p, pedido);
    }

    /// <summary>O Claude acabou de abrir à vista: é para digitar nele.</summary>
    public event Action? ClaudeAberto;

    private void Iniciar(ProjetoViewModel p, string? modo)
    {
        Ver(p);
        Abrir(p, modo);
        Mostrar();
        OnPropertyChanged(nameof(MostrarParado));
        ClaudeAberto?.Invoke();
    }

    public async Task EncerrarAsync(ProjetoViewModel p)
    {
        if (p.Sessao is null) return;
        if (p.Vivo && !await _dialogos.ConfirmAsync("Encerrar o Claude",
                $"Encerrar o Claude de “{p.Nome}”? Ele sai pelo /exit, e o que estiver rodando nele será interrompido."))
            return;

        if (!await SairDoClaudeAsync(p)) return;

        var aFrente = ProjetoAVista == p;
        var lugar = Abertos.IndexOf(p);
        Fechar(p);
        Mostrar();

        // a aba da frente fechou: a que ficou no lugar dela vem para a frente, com o teclado
        // no terminal, e a última dá lugar à anterior. Sem outra aba, fica o quadro do projeto
        if (aFrente && Abertos.Count > 0) Ver(Abertos[Math.Min(lugar, Abertos.Count - 1)]);
        else if (Selecionado == p)
        {
            AtualizarAviso();
            _ = CarregarQuadroAsync(p);
        }
    }

    /// <summary>Ao fechar a janela: nenhum shell fica órfão, e os vigias de pasta param.</summary>
    public void EncerrarTudo()
    {
        foreach (var p in Abertos.ToList()) Fechar(p);
        foreach (var v in _vigias) v.Dispose();
        _vigias.Clear();
        _releitura.Stop();
        _releituraDasSessoes.Stop();
        _vigiaDasRevisoes.Stop();
        _relogioDoConsumo.Stop();
    }

    // ------------------------------------------------------------ atualização

    private Release? _release;

    /// <summary>Encerra o aplicativo sem perguntar pelos terminais, depois de uma atualização.</summary>
    public Action? Sair { get; set; }

    // só os testes trocam: nenhum deles chega à rede, nem abre o navegador
    internal string VersaoEmUso { get; set; } = Atualizador.VersaoEmUso;
    internal Func<Task<Release?>> ProcurarRelease { get; set; } = Atualizador.UltimaReleaseAsync;
    internal Func<string?, bool> PodeTrocar { get; set; } = exe => Atualizador.PodeTrocarSozinho(exe);
    internal Action<string> AbrirPagina { get; set; } = Atualizador.Reabrir;

    /// <summary>Tag da release mais nova que a versão em uso; vazia quando não há.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemAtualizacao), nameof(DicaDoRodape), nameof(RodapeAVista), nameof(RotuloDeAtualizar))]
    private string _atualizacaoTag = "";

    public bool TemAtualizacao => AtualizacaoTag.Length > 0;

    /// <summary>
    /// A pílula ao lado da engrenagem, no pé da árvore: o convite para a versão nova, o andamento
    /// dela ou o erro. Vazia, a pílula some: a versão em uso fica no Sobre das configurações, como
    /// no GNotas.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DicaDoRodape), nameof(RodapeAVista))]
    private string _rodape = "";

    public bool RodapeAVista => TemAtualizacao || Rodape.Length > 0;

    /// <summary>A mensagem de erro não cabe na largura da árvore: inteira, fica aqui.</summary>
    public string DicaDoRodape =>
        Rodape.StartsWith("Não foi possível", StringComparison.Ordinal) ? Rodape
        : TemAtualizacao ? $"Baixar e instalar a versão {AtualizacaoTag}. O GTerm pergunta antes, porque reiniciar encerra os terminais"
        : "Procurar atualização";

    /// <summary>"GTerm 1.0.0.34", ou "GTerm (build local)": o que o Sobre das configurações mostra.</summary>
    public string Versao => VersaoEmUso is { Length: > 0 } versao ? "GTerm " + versao : "GTerm (build local)";

    /// <summary>O que deu a última procura pedida no Sobre: procurando, em dia, versão nova ou o erro.</summary>
    [ObservableProperty]
    private string _situacaoDaVersao = "";

    public string RotuloDeAtualizar => TemAtualizacao ? "Atualizar para " + AtualizacaoTag : "Procurar atualização";

    partial void OnAtualizacaoTagChanged(string value)
    {
        if (value.Length > 0) Rodape = $"Atualizar para {value}";
        else if (Rodape.StartsWith("Atualizar para", StringComparison.Ordinal)) Rodape = "";
    }

    /// <summary>
    /// O botão do Sobre, sem versão nova à vista: só procura e diz o que achou. Achando, aparece o
    /// convite no pé da árvore, e o mesmo botão passa a ser o de atualizar (que é o do rodapé).
    /// </summary>
    [RelayCommand]
    private async Task ProcurarAtualizacao()
    {
        if (VersaoEmUso.Length == 0)
        {
            SituacaoDaVersao = "Build local, sem versão: não há com o que comparar";
            return;
        }

        SituacaoDaVersao = "Procurando atualização…";
        try
        {
            await VerificarAtualizacaoAsync(forcar: true);
        }
        catch (Exception e)
        {
            SituacaoDaVersao = "Não foi possível procurar: " + e.Message;
            return;
        }
        SituacaoDaVersao = TemAtualizacao ? $"Versão nova: {AtualizacaoTag}" : "Em dia: é a versão mais nova";
    }

    /// <summary>
    /// Procura release nova. Build local não é avisado (não tem versão para comparar), e a
    /// API só é consultada uma vez por dia — o resultado anterior fica no workspace.
    /// </summary>
    public async Task VerificarAtualizacaoAsync(bool forcar = false)
    {
        var atual = VersaoEmUso;
        if (atual.Length == 0) return;

        try
        {
            var recente =
                DateTime.TryParse(_workspace.UltimaChecagem, null,
                    System.Globalization.DateTimeStyles.AdjustToUniversal |
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var quando) &&
                DateTime.UtcNow - quando < Atualizador.IntervaloDeChecagem;

            var tag = _workspace.UltimaTagVista ?? "";

            if (forcar || !recente)
            {
                _release = await ProcurarRelease();
                tag = _release?.Tag ?? "";

                _workspace.UltimaChecagem = DateTime.UtcNow.ToString("o");
                _workspace.UltimaTagVista = tag;
                Salvar();
            }

            AtualizacaoTag = tag.Length > 0 && Atualizador.TemNovidade(atual, tag) ? tag : "";
        }
        catch (Exception) when (!forcar)
        {
            // atualização é conveniência: sem rede ou fora da cota, o app segue igual.
            // Pedida pelo usuário, a falha sobe para quem chamou dizer o que houve.
        }
    }

    /// <summary>
    /// O clique no pé da árvore: um só resolve. Procura sempre, porque a versão vista ao abrir
    /// já pode ter sido passada por outra, e havendo uma mais nova pergunta se atualiza. Eram
    /// dois cliques, e o segundo se perdia enquanto o primeiro procurava.
    /// </summary>
    [RelayCommand]
    private async Task Atualizacao()
    {
        if (VersaoEmUso.Length == 0)
        {
            SituacaoDaVersao = "Build local, sem versão: não há com o que comparar";
            return;
        }

        try
        {
            Rodape = "Procurando atualização…";
            await VerificarAtualizacaoAsync(forcar: true);
        }
        catch (Exception e)
        {
            Rodape = "Não foi possível procurar: " + e.Message;
            SituacaoDaVersao = Rodape;
            return;
        }

        // a versão nova sumiu (ou já é esta): o convite sai do rodapé, e o Sobre diz que está em dia
        if (!TemAtualizacao)
        {
            Rodape = "";
            SituacaoDaVersao = "Em dia: é a versão mais nova";
            return;
        }

        Rodape = $"Atualizar para {AtualizacaoTag}"; // desistindo na pergunta, o convite continua
        await AtualizarAgoraAsync();
    }

    /// <summary>
    /// Baixa a release e troca o executável. Só o de arquivo único pode ser trocado por
    /// aqui; no build de pasta resta abrir a página, onde o usuário escolhe o que baixar.
    /// </summary>
    private async Task AtualizarAgoraAsync()
    {
        var trocado = false;
        try
        {
            var exe = Atualizador.CaminhoDoExe();
            var arquivo = _release?.Standalone;

            if (arquivo is null || !PodeTrocar(exe))
            {
                AbrirPagina(_release?.Url is { Length: > 0 } u
                    ? u
                    : $"https://github.com/{Atualizador.Slug}/releases/latest");
                return;
            }

            // achada pelo site (API sem cota), a release não traz o tamanho
            var tamanho = arquivo.Tamanho > 0 ? $" ({arquivo.Tamanho / 1024d / 1024d:N0} MB)" : "";
            if (!await _dialogos.ConfirmAsync("Atualizar o GTerm",
                    $"Baixar a versão {AtualizacaoTag}{tamanho} e reiniciar o aplicativo?\n\n" +
                    "Todos os terminais abertos serão encerrados, com o que estiver rodando neles. " +
                    "O executável atual é guardado como cópia e volta sozinho se algo falhar."))
                return;

            // os avisos de progresso chegam pela fila da tela, e os últimos chegam depois
            // de o download terminar: sem a trava, um "100%" atrasado cobria o que viesse
            // em seguida, inclusive a mensagem de erro
            var baixando = true;
            var progresso = new Progress<double>(p =>
            {
                if (baixando) Rodape = $"Baixando… {p:P0}";
            });
            var baixado = await Atualizador.BaixarAsync(arquivo, Path.GetDirectoryName(exe!)!, progresso);
            baixando = false;

            Rodape = "Instalando…";
            await Task.Delay(50); // dá à tela a vez de mostrar o texto antes da troca
            Atualizador.Trocar(exe!, baixado);
            trocado = true;
            await Atualizador.ReabrirAsync(exe!);

            // o novo processo já está subindo; este sai para liberar o arquivo
            Sair?.Invoke();
        }
        catch (Exception e)
        {
            // com o executável já trocado só faltou reabrir: não é para tentar de novo
            Rodape = trocado ? "Atualizado: feche e abra de novo" : "Não foi possível atualizar: " + e.Message;
        }
    }
}
