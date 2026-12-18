using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GTerm.Controls;
using GTerm.Services;

namespace GTerm.ViewModels;

/// <summary>Um agente no cartão dos agentes. Fica o mesmo objeto enquanto o agente existe: refeito a cada leitura, a animação dele recomeçaria.</summary>
public sealed partial class AgenteViewModel : ObservableObject
{
    public AgenteViewModel(string id) => Id = id;

    public string Id { get; }

    [ObservableProperty] private string _tipo = "";
    [ObservableProperty] private string _glifo = Glifos.Agentes;

    /// <summary>A classe de cor do tipo, a mesma das pílulas (<see cref="Cor"/>).</summary>
    [ObservableProperty] private string _cor = "cinza";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemDescricao))]
    private string _descricao = "";

    [ObservableProperty] private string _modelo = "";
    [ObservableProperty] private string _andamento = "";
    [ObservableProperty] private string _dica = "";
    [ObservableProperty] private bool _rodando;
    [ObservableProperty] private bool _concluido;

    /// <summary>O subagente de um agente fica recuado debaixo dele.</summary>
    [ObservableProperty] private Thickness _recuo;

    public bool TemDescricao => Descricao.Length > 0;

    public void Mostrar(Agente a, DateTime agora)
    {
        Tipo = a.Tipo;
        (Glifo, Cor) = Aparencia(a);
        Descricao = a.Descricao;
        Modelo = a.Modelo;
        Rodando = a.Estado == EstadoDoAgente.Rodando;
        Concluido = a.Estado == EstadoDoAgente.Concluido;
        Recuo = new Thickness((a.Profundidade - 1) * 12, 0, 0, 0);

        var duracao = (Rodando ? agora : a.Fim) - a.Inicio;
        var passos = a.Passos == 1 ? "1 passo" : a.Passos + " passos";
        Andamento = $"{Hora(a.Inicio, agora)} · {Duracao(duracao)} · {passos}" +
                    (Rodando && a.Ferramenta.Length > 0 ? " · " + a.Ferramenta : "");
        var estado = a.Estado switch
        {
            EstadoDoAgente.Rodando => "rodando",
            EstadoDoAgente.Concluido => "concluído",
            _ => "parado",
        };
        Dica = (a.Descricao.Length > 0 ? a.Descricao + "\n" : "") +
               $"{a.Tipo}, {estado}. Passos são as ferramentas que ele usou" +
               (a.Ferramenta.Length > 0 ? $"; a última foi {a.Ferramenta}." : ".");
    }

    /// <summary>O glifo e a cor de cada tipo: a mesma ação tem a mesma cor em todo o app (o code review é laranja).</summary>
    public static (string Glifo, string Cor) Aparencia(Agente a) => a switch
    {
        // a descrição do fork traz também os argumentos ("/code-review high abc..def")
        { Skill: true } when a.Tipo.Split(' ')[0] == "/code-review" => (Glifos.Revisar, "laranja"),
        { Tipo: "Explore" } => (Glifos.Pesquisar, "azul"),
        { Tipo: "Plan" } => (Glifos.Lista, "roxo"),
        { Tipo: "general-purpose" } => (Glifos.Agentes, "verdeAgua"),
        { Proprio: true } => (Glifos.Agentes, "amarelo"),
        _ => (Glifos.Agentes, "cinza"),
    };

    private static string Hora(DateTime quando, DateTime agora) =>
        quando.ToString(quando.Date == agora.Date ? "HH:mm" : "dd/MM HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"40 s", "8 min" ou "1h05".</summary>
    public static string Duracao(TimeSpan d) =>
        d.TotalHours >= 1 ? $"{(int)d.TotalHours}h{d.Minutes:00}"
        : d.TotalSeconds >= 60 ? (int)d.TotalMinutes + " min"
        : Math.Max(0, (int)d.TotalSeconds) + " s";
}

/// <summary>
/// O cartão dos agentes, ao lado do terminal (nota do GNotas, 18/12/2026): os agentes e subagentes
/// que o Claude da conversa chamou, na ordem em que começaram. Quem lê é a janela
/// (<see cref="MainViewModel.LerAgentesAsync"/>).
/// </summary>
public sealed partial class AgentesViewModel : ObservableObject
{
    public ObservableCollection<AgenteViewModel> Linhas { get; } = new();

    [ObservableProperty] private string _titulo = "conversa da aba";
    [ObservableProperty] private bool _temAgentes;
    [ObservableProperty] private string _aviso = "lendo…";
    [ObservableProperty] private string _contagem = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemAnteriores))]
    private string _anteriores = "";

    public bool TemAnteriores => Anteriores.Length > 0;

    /// <summary>Outro projeto à vista: os agentes do anterior saem enquanto os dele são lidos.</summary>
    public void Limpar()
    {
        Linhas.Clear();
        TemAgentes = false;
        Aviso = "lendo…";
        Anteriores = "";
    }

    /// <param name="lidos">Null: não há conversa (o projeto nunca teve, ou o Claude da aba ainda não a abriu).</param>
    /// <param name="aberta">É a conversa do Claude aberto na aba; senão, a última do projeto.</param>
    public void Mostrar(AgentesDaConversa? lidos, bool aberta, DateTime agora)
    {
        Titulo = aberta ? "conversa da aba" : "última conversa";
        var agentes = lidos?.Agentes ?? Array.Empty<Agente>();

        // no lugar, pelo id: quem continua na lista continua sendo o mesmo objeto
        for (var i = Linhas.Count - 1; i >= 0; i--)
            if (agentes.All(a => a.Id != Linhas[i].Id))
                Linhas.RemoveAt(i);
        for (var i = 0; i < agentes.Count; i++)
        {
            var a = agentes[i];
            var j = IndiceDe(a.Id);
            if (j < 0) Linhas.Insert(i, new AgenteViewModel(a.Id));
            else if (j != i) Linhas.Move(j, i);
            Linhas[i].Mostrar(a, agora);
        }

        TemAgentes = Linhas.Count > 0;
        Aviso = lidos is null
            ? aberta ? "O Claude ainda não começou a conversa." : "Nenhuma conversa neste projeto."
            : "Esta conversa ainda não chamou nenhum agente.";

        var rodando = agentes.Count(a => a.Estado == EstadoDoAgente.Rodando);
        var total = (lidos?.Anteriores ?? 0) + agentes.Count;
        Contagem = rodando > 0 ? $"{rodando} de {total} rodando" : total == 1 ? "1 agente" : total + " agentes";
        Anteriores = lidos is { Anteriores: > 0 and var n }
            ? $"e mais {n} anterior{(n == 1 ? "" : "es")}, fora da lista"
            : "";
    }

    private int IndiceDe(string id)
    {
        for (var i = 0; i < Linhas.Count; i++)
            if (Linhas[i].Id == id)
                return i;
        return -1;
    }
}

public sealed partial class MainViewModel
{
    private readonly AgentesDoClaude _agentesDoClaude = new();
    private bool _lendoAgentes, _agentesPendentes;
    private ProjetoViewModel? _agentesDe;
    private DateTime _agentesLidosEm;

    /// <summary>Leitura em curso: a que for pedida agora fica para depois dela. O teste espera ela sair.</summary>
    internal bool LendoAgentes => _lendoAgentes;

    public AgentesViewModel Agentes { get; } = new();

    /// <summary>A pílula do canto está acesa: o cartão aparece com qualquer projeto à vista.</summary>
    public bool AgentesLigado => _workspace.Agentes;

    public bool AgentesVisivel => _workspace.Agentes && ProjetoAVista is not null;

    /// <summary>Abre ou fecha o cartão dos agentes, e lembra a escolha. É da janela, não do projeto.</summary>
    [RelayCommand]
    private void AlternarAgentes()
    {
        _workspace.Agentes = !_workspace.Agentes;
        Salvar();
        OnPropertyChanged(nameof(AgentesLigado));
        AcompanharAgentes();
    }

    private void AcompanharAgentes()
    {
        OnPropertyChanged(nameof(AgentesVisivel));
        if (AgentesVisivel) _ = LerAgentesAsync(forcar: true);
    }

    /// <summary>
    /// Os agentes da conversa do projeto à vista, fora da tela: a da aba a cada volta do relógio
    /// de 2 s (só o que os agentes acrescentaram é lido), e a última do projeto sem o Claude na aba
    /// ao vir à vista e depois a cada minuto, porque achá-la é listar as conversas dele.
    /// </summary>
    /// <param name="forcar">Lê mesmo que o projeto sem Claude tenha sido lido há menos de um minuto.</param>
    internal async Task LerAgentesAsync(bool forcar = false)
    {
        if (!AgentesVisivel || ProjetoAVista is not { } p) return;
        if (_lendoAgentes)
        {
            _agentesPendentes = true;
            return;
        }

        var agora = Relogio();
        var pid = p.Sessao?.Pid;
        if (!forcar && pid is null && _agentesDe == p && agora >= _agentesLidosEm &&
            agora - _agentesLidosEm < TimeSpan.FromMinutes(1))
            return;

        _lendoAgentes = true;
        try
        {
            if (_agentesDe != p)
            {
                _agentesDe = p;
                Agentes.Limpar();
            }

            var conta = ClaudeHooks.PastaDaConta(_workspace.ContaDasSessoes);
            var pasta = p.Pasta;
            var lidos = await Task.Run(() =>
            {
                // com o Claude aberto, a conversa dele; sem ele (parado, ou saiu), a última do projeto
                var aberta = pid is { } n ? ConsumoDoClaude.SessaoDoProcesso(conta, n) : null;
                var id = pid is null ? ConsumoDoClaude.UltimaSessao(conta, pasta) : aberta?.Id;
                if (id is null) return null;

                var onde = aberta is { Pasta.Length: > 0 } a ? a.Pasta : pasta;
                // sem o Claude na aba, a conversa pode estar aberta em outro terminal (o cia)
                var viva = pid is not null || SessoesDoClaude.Abertas(conta).ContainsKey(id);
                return _agentesDoClaude.Ler(conta, onde, id, viva, agora);
            });

            // enquanto lia, outro projeto pode ter vindo para a frente: a volta seguinte é dele
            if (ProjetoAVista == p)
            {
                Agentes.Mostrar(lidos, pid is not null, agora);
                // o minuto só vale entre leituras sem o Claude: quando ele sai, a volta seguinte já lê
                _agentesLidosEm = pid is null ? agora : default;
            }
        }
        finally
        {
            _lendoAgentes = false;
            if (_agentesPendentes)
            {
                _agentesPendentes = false;
                _ = LerAgentesAsync(forcar: true);
            }
        }
    }
}
