using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaTerminal;
using GTerm.Controls;
using GTerm.Models;
using GTerm.Services;
using GTerm.ViewModels;
using GTerm.Views;
using Xunit;

namespace GTerm.Tests;

public class ShellsTests
{
    [Fact]
    public void PowerShell7QuandoEstaNoPathSenaoOQueVemComOWindows()
    {
        var com = Shells.Comando("pwsh", f => f == @"C:\ps7\pwsh.exe", @"C:\outra;C:\ps7");
        Assert.StartsWith("\"C:\\ps7\\pwsh.exe\" -NoLogo -NoExit -EncodedCommand ", com.Linha);

        var sem = Shells.Comando("pwsh", _ => false, @"C:\outra");
        Assert.StartsWith("powershell.exe -NoLogo -NoExit -EncodedCommand ", sem.Linha);
    }

    [Fact]
    public void GitBashUsaOBashDaInstalacaoENaoOMintty()
    {
        var (linha, ambiente) = Shells.Comando("gitbash",
            f => f is @"C:\Git\cmd\git.exe" or @"C:\Git\bin\bash.exe", @"C:\Git\cmd");

        Assert.Equal("\"C:\\Git\\bin\\bash.exe\" --login -i", linha);
        Assert.Equal("1", ambiente!["CHERE_INVOKING"]);
    }

    [Fact]
    public void GitBashAusenteDizOQueFazer()
    {
        var erro = Assert.Throws<FileNotFoundException>(() => Shells.Comando("gitbash", _ => false, ""));
        Assert.Contains("Git Bash não encontrado", erro.Message);
    }

    [Fact]
    public void ShellDesconhecidoCaiNoPadrao() => Assert.Equal(Shells.Padrao, Shells.Achar("zsh").Id);
}

public class BarraDeTituloTests
{
    /// <summary>No Windows 11 a barra de título leva a cor do fundo da janela, no formato dele (0x00BBGGRR).</summary>
    [Fact]
    public void ACorDaBarraEADoFundoDaJanela()
    {
        Assert.Equal(0x14100F, BarraDeTitulo.CorDaBarra(Avalonia.Media.Brush.Parse("#0F1014")));
        Assert.Equal(0x0000FF, BarraDeTitulo.CorDaBarra(Avalonia.Media.Brushes.Red));

        // fundo que não é uma cor cheia não tem o que pintar: fica a barra do sistema
        Assert.Null(BarraDeTitulo.CorDaBarra(null));
        Assert.Null(BarraDeTitulo.CorDaBarra(Avalonia.Media.Brushes.Transparent));
        Assert.Null(BarraDeTitulo.CorDaBarra(Avalonia.Media.Brush.Parse("#800F1014")));
    }

    /// <summary>
    /// Os botões da janela são os do Windows, não pílulas (EV13): a altura inteira da faixa e, com o
    /// mouse em cima, o fundo do Windows 11 (o vermelho dele no fechar). Na janela de verdade eles só
    /// existem com a faixa na barra de título, que os testes sem tela não têm: aqui ficam numa comum.
    /// </summary>
    [AvaloniaFact]
    public void OsBotoesDaJanelaSaoOsDoWindows()
    {
        // a altura é a que a MainWindow dá a eles (AjustarBotoesDaJanela): o tema os limita a 30
        var botoes = new Avalonia.Controls.Chrome.CaptionButtons
        {
            MaxHeight = double.PositiveInfinity,
            MinHeight = 40,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
        };
        var janela = new Window { Width = 300, Height = 100, Content = botoes };
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();

            var todos = botoes.GetVisualDescendants().OfType<Button>().Where(b => b.IsVisible).ToList();
            Assert.Equal(3, todos.Count);
            Assert.All(todos, b => Assert.Equal(40, b.Bounds.Height)); // eram 28, os da pílula

            var fechar = todos.Single(b => b.Name == "PART_CloseButton");
            var minimizar = todos.Single(b => b.Name == "PART_MinimizeButton");
            void PassarPorCima(Button b, bool em)
            {
                ((IPseudoClasses)b.Classes).Set(":pointerover", em);
                Dispatcher.UIThread.RunJobs();
            }
            Avalonia.Media.Color Fundo(Button b)
            {
                PassarPorCima(b, true);
                var cor = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(
                    b.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First().Background).Color;
                PassarPorCima(b, false);
                return cor;
            }
            Assert.Equal(Avalonia.Media.Color.Parse("#C42B1C"), Fundo(fechar)); // era o #F1707A
            Assert.Equal(Avalonia.Media.Color.Parse("#0FFFFFFF"), Fundo(minimizar));

            // com a janela atrás de outra, os símbolos se apagam; o do fechar aceso, não
            double Simbolo(Button b) => b.GetVisualDescendants().OfType<Viewbox>().Single().Opacity;
            botoes.Classes.Add("inativa");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0.4, Simbolo(minimizar));
            PassarPorCima(fechar, true);
            Assert.Equal(1, Simbolo(fechar));
        }
        finally
        {
            janela.Close();
        }
    }

    /// <summary>
    /// Clicar em minimizar ou maximizar não tira o teclado do terminal. Os botões da janela são
    /// botões do Avalonia, e o clique neles pegava o foco; ao voltar, o Avalonia devolve o foco ao
    /// último dono, que era o botão, e o terminal ficava sem cursor até um clique nele. Aqui o
    /// terminal é uma caixa de texto: o que conta é quem fica com o foco.
    /// </summary>
    [AvaloniaFact]
    public void OsBotoesDaJanelaNaoTiramOTecladoDoTerminal()
    {
        var botoes = new Avalonia.Controls.Chrome.CaptionButtons { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var terminal = new TextBox();
        var painel = new DockPanel();
        DockPanel.SetDock(botoes, Dock.Top);
        painel.Children.Add(botoes);
        painel.Children.Add(terminal);
        var janela = new Window { Width = 300, Height = 200, Content = painel };
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            terminal.Focus();

            foreach (var nome in new[] { "PART_MinimizeButton", "PART_RestoreButton" })
            {
                var botao = botoes.GetVisualDescendants().OfType<Button>().Single(b => b.Name == nome);
                var meio = botao.TranslatePoint(new Point(botao.Bounds.Width / 2, botao.Bounds.Height / 2), janela)!.Value;
                janela.MouseDown(meio, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.Same(terminal, janela.FocusManager!.GetFocusedElement());
                janela.MouseUp(meio, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                janela.WindowState = WindowState.Normal;
                Dispatcher.UIThread.RunJobs();
            }
            Assert.Same(terminal, janela.FocusManager!.GetFocusedElement());
        }
        finally
        {
            janela.Close();
        }
    }
}

public class AtividadeTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void EnterComecaEAMarcaDoPromptTerminaComOCodigoDeSaida()
    {
        var a = new Atividade();

        a.Saida(B("\x1b]133;D;0\x07PS> "), T0); // primeiro prompt: nada rodou ainda
        Assert.Equal(EstadoDoTerminal.Ocioso, a.Estado);

        a.Entrada(B("dir"), T0);
        Assert.Equal(EstadoDoTerminal.Ocioso, a.Estado);
        a.Entrada(B("\r"), T0);
        Assert.Equal(EstadoDoTerminal.Rodando, a.Estado);

        a.Saida(B("saída\r\n\x1b]133;D;0\x07PS> "), T0);
        Assert.Equal(EstadoDoTerminal.Concluido, a.Estado);

        a.Entrada(B("\r"), T0);
        a.Saida(B("\x1b]133;D;3\x07PS> "), T0);
        Assert.Equal(EstadoDoTerminal.Erro, a.Estado);
    }

    /// <summary>O cmd fecha com ESC \ e não informa código; e a leitura corta em qualquer byte.</summary>
    [Fact]
    public void MarcaCortadaEntrePedacosESemCodigo()
    {
        var a = new Atividade();
        a.Entrada(B("\r"), T0);

        foreach (var pedaco in new[] { "ok\r\n\x1b", "]13", "3;D\x1b", "\\C:\\>" })
            a.Saida(B(pedaco), T0);

        Assert.Equal(EstadoDoTerminal.Concluido, a.Estado);
    }

    [Fact]
    public void CampainhaNoMeioDoComandoPedeAtencaoAteAlguemDigitar()
    {
        var a = new Atividade();
        a.Saida(B("\x07"), T0); // no prompt (Tab sem opção) não é pedido de nada
        Assert.Equal(EstadoDoTerminal.Ocioso, a.Estado);

        a.Entrada(B("\r"), T0);
        a.Saida(B("Continuar? \x07"), T0);
        a.Saida(B("(s/n) "), T0);
        Assert.Equal(EstadoDoTerminal.Aguardando, a.Estado);

        a.Entrada(B("s"), T0);
        Assert.Equal(EstadoDoTerminal.Rodando, a.Estado);

        a.Saida(B("\x1b]9;4;1;50\x07"), T0); // barra de progresso não é notificação
        Assert.Equal(EstadoDoTerminal.Rodando, a.Estado);
        a.Saida(B("\x1b]9;terminei de pensar\x07"), T0);
        Assert.Equal(EstadoDoTerminal.Aguardando, a.Estado);
    }

    [Fact]
    public void SilencioViraAguardandoEVoltaQuandoASaidaRetoma()
    {
        var a = new Atividade();
        a.Entrada(B("\r"), T0);

        a.Tique(T0 + Atividade.Silencio - TimeSpan.FromSeconds(1));
        Assert.Equal(EstadoDoTerminal.Rodando, a.Estado);

        a.Tique(T0 + Atividade.Silencio);
        Assert.Equal(EstadoDoTerminal.Aguardando, a.Estado);

        a.Saida(B("compilando..."), T0 + Atividade.Silencio);
        Assert.Equal(EstadoDoTerminal.Rodando, a.Estado);
    }
}

public class ClaudeTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    /// <summary>Com o Claude aberto o estado é o que os hooks dizem, do cia até a saída.</summary>
    [Fact]
    public void AvisosDoClaudeMandamNoEstado()
    {
        var a = new Atividade();
        a.Entrada(B("cia Financeiro\r"), T0);
        Assert.Equal(EstadoDoTerminal.Rodando, a.Estado);

        a.Claude("pronto"); // abriu e está parado no prompt dele
        Assert.Equal(EstadoDoTerminal.Ocioso, a.Estado);

        a.Entrada(B("\r"), T0); // Enter em menu ou quebra de linha não é pedido
        Assert.Equal(EstadoDoTerminal.Ocioso, a.Estado);

        a.Claude("rodando");
        a.Tique(T0 + TimeSpan.FromMinutes(3)); // pensar calado não é esperar
        Assert.Equal(EstadoDoTerminal.Rodando, a.Estado);

        a.Claude("aguardando");
        a.Saida(B("Permitir este comando?"), T0);
        Assert.Equal(EstadoDoTerminal.Aguardando, a.Estado);
        a.Entrada(B("1"), T0); // respondeu: volta a rodar sem esperar o próximo aviso
        Assert.Equal(EstadoDoTerminal.Rodando, a.Estado);

        a.Claude("concluido");
        Assert.Equal(EstadoDoTerminal.Concluido, a.Estado);

        a.Claude("rodando");
        a.Saida(B("\x1b]133;D;1\x07PS> "), T0); // morreu sem avisar: o prompt do shell voltou
        Assert.Equal(EstadoDoTerminal.Erro, a.Estado);
        a.Entrada(B("\r"), T0); // e o Enter volta a valer
        Assert.Equal(EstadoDoTerminal.Rodando, a.Estado);
    }

    /// <summary>
    /// Os arquivos do Claude e dos hooks são lidos sem travar quem grava. O File.ReadAllText
    /// só compartilha leitura: com o arquivo aberto para gravação ele falha, e aberto por ele
    /// quem falha é a gravação do outro, que foi o que derrubou a esteira da 1.0.0.29. A
    /// regra vale nos dois sentidos, e o primeiro dá para reproduzir sem depender da sorte.
    /// </summary>
    [Fact]
    public void ArquivoDoClaudeLidoSemTravarQuemGrava()
    {
        var arquivo = Path.Combine(Directory.CreateTempSubdirectory("gterm-compartilhado-").FullName, "agent-a1.meta.json");
        File.WriteAllText(arquivo, """{ "finished": true }""");

        // como o Claude grava: aberto para escrita, deixando os outros lerem, gravarem e apagarem
        using (new FileStream(arquivo, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.Throws<IOException>(() => File.ReadAllText(arquivo));
            Assert.Equal("""{ "finished": true }""", Compartilhado.Texto(arquivo));
        }

        // e com ele aberto pela leitura, a gravação passa
        using (new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            File.WriteAllText(arquivo, "pronto 1");
        Assert.Equal("pronto 1", Compartilhado.Texto(arquivo));

        Directory.Delete(Path.GetDirectoryName(arquivo)!, true);
    }

    [Fact]
    public void InstalarERemoverHooksPreservaOQueJaHavia()
    {
        var conta = Directory.CreateTempSubdirectory("gterm-conta-").FullName;
        try
        {
            var arquivo = Path.Combine(conta, "settings.json");
            File.WriteAllText(arquivo, """
                {
                  "model": "opus",
                  "language": "português",
                  "hooks": { "Stop": [ { "hooks": [ { "type": "command", "command": "echo do-usuario" } ] } ] }
                }
                """);

            Assert.False(ClaudeHooks.Instalado(conta));
            ClaudeHooks.Instalar(conta, @"D:\Apps\GTerm\GTerm.exe");
            ClaudeHooks.Instalar(conta, @"D:\Apps\GTerm\GTerm.exe"); // de novo não duplica
            Assert.True(ClaudeHooks.Instalado(conta));

            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(arquivo))!;
            Assert.Equal("português", json["language"]!.GetValue<string>());
            Assert.Equal(2, json["hooks"]!["Stop"]!.AsArray().Count);
            Assert.Equal("D:/Apps/GTerm/GTerm.exe --estado concluido",
                json["hooks"]!["Stop"]![1]!["hooks"]![0]!["command"]!.GetValue<string>());
            Assert.Equal("permission_prompt|elicitation_dialog",
                json["hooks"]!["Notification"]![0]!["matcher"]!.GetValue<string>());
            Assert.Contains("\"model\": \"opus\"", File.ReadAllText(arquivo + ".antes-do-gterm"));

            // o app mudou de pasta: os hooks continuam lá, mas chamam o executável antigo
            const string novo = @"D:\Programas\GTerm\GTerm.exe";
            Assert.False(ClaudeHooks.Desatualizado(conta, @"d:\apps\gterm\GTerm.exe"));
            Assert.True(ClaudeHooks.Desatualizado(conta, novo));
            Assert.Equal(new[] { conta }, ClaudeHooks.Corrigir(new[] { conta }, novo));
            Assert.Empty(ClaudeHooks.Corrigir(new[] { conta }, novo));
            json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(arquivo))!;
            Assert.Equal("D:/Programas/GTerm/GTerm.exe --estado concluido",
                json["hooks"]!["Stop"]![1]!["hooks"]![0]!["command"]!.GetValue<string>());

            ClaudeHooks.Remover(conta);
            Assert.False(ClaudeHooks.Instalado(conta));
            Assert.False(ClaudeHooks.Desatualizado(conta, novo)); // sem hooks não há o que corrigir
            json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(arquivo))!;
            Assert.Equal("echo do-usuario", json["hooks"]!["Stop"]![0]!["hooks"]![0]!["command"]!.GetValue<string>());
            Assert.Null(json["hooks"]!["Notification"]);
            Assert.Equal("opus", json["model"]!.GetValue<string>());
        }
        finally
        {
            Directory.Delete(conta, true);
        }
    }

    /// <summary>
    /// A conta padrão informada por extenso não vira CLAUDE_CONFIG_DIR: com a variável o
    /// Claude deixa de achar o login dela e pede para entrar de novo.
    /// </summary>
    [Fact]
    public void ContaPadraoNaoVaiParaOAmbienteDoTerminal()
    {
        var padrao = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");

        foreach (var conta in new[] { "", padrao, padrao.ToUpperInvariant() + "\\" })
        {
            var ambiente = Arranque.DoProjeto(new Projeto { Shell = "cmd", Conta = conta }).Ambiente!;
            Assert.False(ambiente.ContainsKey("CLAUDE_CONFIG_DIR"), conta);
        }

        var outra = Arranque.DoProjeto(new Projeto { Shell = "cmd", Conta = padrao + "-bm" }).Ambiente!;
        Assert.Equal(padrao + "-bm", outra["CLAUDE_CONFIG_DIR"]);

        // o Claude usa o cursor do terminal (a barra), não o bloco que ele desenha
        var claude = Arranque.DoClaude(new Projeto(), "claude.exe", "").Ambiente!;
        Assert.Equal("1", claude["CLAUDE_CODE_NATIVE_CURSOR"]);
        Assert.False(claude.ContainsKey("CLAUDE_CONFIG_DIR"));
    }

    [Fact]
    public void ArgumentoQueNaoEDeHookAbreOAppNormalmente()
    {
        Assert.False(ClaudeHooks.Avisar(Array.Empty<string>()));
        Assert.False(ClaudeHooks.Avisar(new[] { "arquivo.txt" }));
        Assert.Equal("aguardando", ClaudeHooks.Evento("aguardando 638000000000000000"));
    }
}

public class ConPtyTests
{
    /// <summary>O que se escreve chega ao shell, a saída volta, e ele abre na pasta pedida.</summary>
    [Fact]
    public async Task CmdNoPseudoconsoleRespondeNaPastaPedida()
    {
        var pasta = Directory.CreateTempSubdirectory("gterm-pty-").FullName;
        try
        {
            using var pty = ConPty.Iniciar("cmd.exe", pasta, 120, 30);

            var saida = new StringBuilder();
            _ = Task.Run(() =>
            {
                var buf = new byte[4096];
                try
                {
                    int n;
                    while ((n = pty.Saida.Read(buf, 0, buf.Length)) > 0)
                        lock (saida) saida.Append(Encoding.UTF8.GetString(buf, 0, n));
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
            });

            pty.Escrever(Encoding.UTF8.GetBytes("set /a 40+2 & cd\r"));

            var relogio = Stopwatch.StartNew();
            string texto;
            do
            {
                await Task.Delay(100);
                lock (saida) texto = saida.ToString();
            } while (!texto.Contains("42") && relogio.Elapsed < TimeSpan.FromSeconds(20));

            Assert.Contains("42", texto);
            Assert.Contains(Path.GetFileName(pasta), texto);
        }
        finally
        {
            try { Directory.Delete(pasta, true); } catch (IOException) { }
        }
    }
}

/// <summary>O caminho da saída do processo até a tela: a fila entre as duas threads e o interpretador.</summary>
public class SaidaDoTerminalTests
{
    /// <summary>
    /// Vídeo inverso (SGR 7) com a cor padrão troca o texto e o fundo do terminal, como no Windows
    /// Terminal. O oh-my-posh (tema paradox) abre o prompt com um triângulo (U+E0B0) amarelo de
    /// fundo padrão, inverso: ele saía branco, e o inverso sem cor nenhuma não invertia.
    /// </summary>
    [AvaloniaFact]
    public void InversoComACorPadraoTrocaTextoEFundo()
    {
        // dez blocos como o começo do prompt, e o resto da linha em espaços inversos sem cor
        var cores = Pixels("\x1b[38;2;255;233;170;49m\x1b[7m" + new string('█', 10) + "\x1b[0m\x1b[7m" + new string(' ', 30) + "\x1b[0m",
            (20, 3), (150, 3));

        Assert.Equal(FundoPadrao, cores[0]); // o texto inverso fica na cor do fundo
        Assert.Equal(Avalonia.Media.Colors.White, cores[1]); // e o fundo inverso, na do texto
    }

    /// <summary>
    /// Cor RGB com vermelho e verde em zero continua RGB: o XTerm.NET devolve só o número, e o azul
    /// puro (255) saía como a cor 255 da paleta, cinza.
    /// </summary>
    [AvaloniaFact]
    public void CorRgbNaoViraCorDaPaleta()
    {
        var cores = Pixels("\x1b[48;2;0;0;255m" + new string(' ', 30) + "\x1b[0m", (20, 3));

        Assert.Equal(Avalonia.Media.Color.FromRgb(0, 0, 255), cores[0]);
    }

    private static readonly Avalonia.Media.Color FundoPadrao = Avalonia.Media.Color.FromRgb(0x14, 0x15, 0x1B);

    /// <summary>O texto escrito num terminal de 300 x 100 e a cor de cada ponto, já desenhado.</summary>
    private static Avalonia.Media.Color[] Pixels(string texto, params (int X, int Y)[] pontos)
    {
        var modelo = new TerminalControlModel(new TerminalOptions { Cols = 40, Rows = 3 });
        var terminal = new TerminalControl { Model = modelo, DefaultBackground = new Avalonia.Media.SolidColorBrush(FundoPadrao) };
        var janela = new Window { Width = 300, Height = 100, Content = terminal };
        janela.Show();
        Dispatcher.UIThread.RunJobs();
        modelo.Feed(texto);

        // na suíte inteira o quadro às vezes ainda é o de antes do texto (só o fundo): captura
        // de novo até algum ponto sair do fundo, certo ou errado
        Avalonia.Media.Color[] cores = [];
        for (var i = 0; i < 50 && cores.All(c => c == FundoPadrao); i++)
        {
            Dispatcher.UIThread.RunJobs();
            using var quadro = janela.CaptureRenderedFrame()!;
            using var bits = quadro.Lock();
            cores = pontos.Select(p =>
            {
                var cor = Avalonia.Media.Color.FromUInt32((uint)System.Runtime.InteropServices.Marshal.ReadInt32(bits.Address, (p.Y * bits.RowBytes) + (p.X * 4)));
                return bits.Format == Avalonia.Platform.PixelFormats.Rgba8888 ? Avalonia.Media.Color.FromArgb(cor.A, cor.B, cor.G, cor.R) : cor;
            }).ToArray();
        }

        janela.Close();
        return cores;
    }

    /// <summary>
    /// A leitura para onde o pipe quiser, e a tela tira um tanto por vez: em qualquer corte,
    /// o caractere pela metade espera o resto, e nada vira "�".
    /// </summary>
    [Fact]
    public void FilaNaoCortaCaractere()
    {
        var bytes = Encoding.UTF8.GetBytes("ação ● ⎿ 😀 fim");
        foreach (var maximo in new[] { 1, 2, 3, 5, 1024 })
            for (var corte = 0; corte <= bytes.Length; corte++)
            {
                var fila = new FilaDeSaida();
                var pedacos = new List<string>();
                void TirarTudo()
                {
                    bool falta;
                    var voltas = 0;
                    do
                    {
                        Assert.True(++voltas <= bytes.Length + 1, "a fila diz que falta e não tira nada");
                        (var dados, falta) = fila.Tirar(maximo);
                        // com o máximo menor que o caractere, ele passa inteiro
                        if (dados.Length > 0) pedacos.Add(Encoding.UTF8.GetString(dados));
                    } while (falta);
                }

                fila.Juntar(bytes[..corte], corte);
                TirarTudo();
                fila.Juntar(bytes[corte..], bytes.Length - corte);
                TirarTudo();

                Assert.Equal("ação ● ⎿ 😀 fim", string.Concat(pedacos));
                Assert.DoesNotContain(pedacos, p => p.Contains('�'));
            }
    }

    /// <summary>Só uma tirada agendada por vez: o que chega enquanto ela espera vai junto.</summary>
    [Fact]
    public void FilaAgendaUmaVez()
    {
        var fila = new FilaDeSaida();
        var abc = Encoding.UTF8.GetBytes("abc");

        Assert.True(fila.Juntar(abc, 3));
        Assert.False(fila.Juntar(abc, 3));

        var (dados, falta) = fila.Tirar(4);
        Assert.Equal("abca", Encoding.UTF8.GetString(dados));
        Assert.True(falta); // sobrou "bc": quem tirou agenda a próxima
        Assert.False(fila.Juntar(abc, 3));

        (dados, falta) = fila.Tirar(100);
        Assert.Equal("bcabc", Encoding.UTF8.GetString(dados));
        Assert.False(falta);
        Assert.True(fila.Juntar(abc, 3)); // vazia: a próxima leitura agenda de novo
    }

    /// <summary>
    /// O ESC[3J apaga o histórico e deixa a tela, como no Windows Terminal. O Claude manda ao
    /// redesenhar a conversa; a 1.0.12 do XTerm.NET apagava a tela e guardava o histórico.
    /// </summary>
    [AvaloniaFact]
    public void ApagarOHistoricoDeixaATela()
    {
        var modelo = new TerminalControlModel(new TerminalOptions { Cols = 40, Rows = 5, Scrollback = 100 });
        modelo.Feed(string.Join("\r\n", Enumerable.Range(1, 20).Select(i => "linha " + i)));
        Assert.True(modelo.MaxScrollback > 0);

        modelo.Feed("\x1b[3J");

        Assert.Equal(0, modelo.MaxScrollback);
        var tela = string.Join("\n", Enumerable.Range(0, modelo.Terminal.Rows).Select(i => modelo.Terminal.Engine.GetLine(i)));
        Assert.Contains("linha 20", tela);
    }
}

/// <summary>
/// O que o GTerm lê do cia: as bases, o estado dele (favoritos e recentes) e a sessão que
/// ele retoma. Tudo em pastas temporárias.
/// </summary>
public class CiaTests : IDisposable
{
    private readonly string _raiz = Directory.CreateTempSubdirectory("gterm-cia-").FullName;

    public void Dispose()
    {
        try
        {
            // os objetos do git são somente leitura
            foreach (var f in Directory.EnumerateFiles(_raiz, "*", SearchOption.AllDirectories))
                File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(_raiz, true);
        }
        catch (IOException) { }
    }

    [Fact]
    public void ProjetosDasBasesComOTipoComoNoCia()
    {
        var b = Path.Combine(_raiz, "DBISAM");
        void Projeto(string nome, string? arquivo)
        {
            Directory.CreateDirectory(Path.Combine(b, nome));
            if (arquivo is not null) File.WriteAllText(Path.Combine(b, nome, arquivo), "");
        }
        Projeto("Financeiro", "Financeiro.dpr");
        Projeto("bm-api", "BmApi.csproj");
        Projeto("Painel", "go.mod");
        Projeto("site", "package.json");
        Projeto("scripts", "gera.py");
        Projeto("Setup", "publicar.ps1");
        Projeto("Docs", null);
        var oculta = Directory.CreateDirectory(Path.Combine(b, ".vs"));
        oculta.Attributes |= FileAttributes.Hidden;

        var projetos = Cia.Projetos(new[] { b + "\\", Path.Combine(_raiz, "não-existe") });

        Assert.Equal(new[] { "bm-api", "Docs", "Financeiro", "Painel", "scripts", "Setup", "site" },
            projetos.Select(p => p.Nome));
        Assert.Equal(new[] { "csharp", "pasta", "delphi", "go", "python", "pwsh", "node" },
            projetos.Select(p => p.Tipo));
        Assert.All(projetos, p => Assert.Equal(b, p.Base));
        Assert.Equal(char.ConvertFromUtf32(0xF0B0B), Cia.Icone("delphi").Glifo);
    }

    /// <summary>
    /// Pasta sem tipo que junta projetos (Tools, Testes64) abre na árvore: o que ela tem dentro
    /// vem como projeto da mesma base. Projeto com subpasta (Win32) não abre, nem a pasta que só
    /// tem pasta oculta. A pasta de dentro lembrada (um favorito) se acha pelo caminho.
    /// </summary>
    [Fact]
    public void PastaSemTipoComSubpastasAbreComoNoExplorer()
    {
        var b = Path.Combine(_raiz, "DBISAM");
        Directory.CreateDirectory(Path.Combine(b, "Tools", "FixRec", "Win32"));
        File.WriteAllText(Path.Combine(b, "Tools", "FixRec", "FixRec.dpr"), "");
        Directory.CreateDirectory(Path.Combine(b, "Tools", "Velhos", "Bina"));
        Directory.CreateDirectory(Path.Combine(b, "Docs"));
        Directory.CreateDirectory(Path.Combine(b, "SoGit", ".git")).Attributes |= FileAttributes.Hidden;

        var projetos = Cia.Projetos(new[] { b });
        Assert.Equal(new[] { "Docs", "SoGit", "Tools" }, projetos.Select(p => p.Nome));
        Assert.Equal(new[] { false, false, true }, projetos.Select(p => p.Subpastas));

        var tools = projetos.Single(p => p.Nome == "Tools");
        var dentro = Cia.Dentro(tools.Pasta, tools.Base);
        Assert.Equal(new[] { "FixRec", "Velhos" }, dentro.Select(p => p.Nome));
        Assert.Equal(new[] { "delphi", "pasta" }, dentro.Select(p => p.Tipo));
        Assert.Equal(new[] { false, true }, dentro.Select(p => p.Subpastas)); // o Win32 do FixRec não conta
        Assert.All(dentro, p => Assert.Equal(b, p.Base));
        Assert.Empty(Cia.Dentro(Path.Combine(b, "não-existe"), b));

        var fixRec = Path.Combine(b, "Tools", "FixRec");
        Assert.Equal(dentro[0], Cia.PastaDeDentro(fixRec + "\\", new[] { _raiz + "\\outra", b + "\\" }));
        Assert.Null(Cia.PastaDeDentro(tools.Pasta, new[] { b })); // o primeiro nível vem da base
        Assert.Null(Cia.PastaDeDentro(Path.Combine(b, "Tools", "Sumiu"), new[] { b }));
        Assert.Null(Cia.PastaDeDentro(fixRec, new[] { Path.Combine(_raiz, "Private") }));
        Directory.CreateDirectory(b + "X\\Tools\\FixRec");
        Assert.Null(Cia.PastaDeDentro(b + "X\\Tools\\FixRec", new[] { b })); // DBISAMX não é a base DBISAM
    }

    /// <summary>
    /// O ConvertTo-Json do PowerShell grava lista de um item só como o item, e o formato
    /// antigo do estado guardava só o nome do projeto.
    /// </summary>
    [Fact]
    public void EstadoDoCiaNoFormatoDeleENoAntigo()
    {
        var arquivo = Path.Combine(_raiz, "estado.json");
        Assert.Same(EstadoDoCia.Vazio, Cia.LerEstado(arquivo));

        File.WriteAllText(arquivo, """
            {
              "favoritos": "Financeiro",
              "recentes": [
                { "nome": "Notas", "quando": "2026-10-27T22:18:50", "pedido": 6529, "modo": "writer" },
                { "caminho": "D:\\Projetos\\Private\\GTerm", "nome": "GTerm", "quando": "", "pedido": "", "modo": "memória" }
              ]
            }
            """);
        var estado = Cia.LerEstado(arquivo)!;

        Assert.Equal(new[] { "Financeiro" }, estado.Favoritos);
        Assert.Equal("Notas", estado.Recentes[0].Referencia);
        Assert.Equal(new DateTime(2026, 10, 27, 22, 18, 50), estado.Recentes[0].Quando);
        Assert.Equal("6529", estado.Recentes[0].Pedido);
        Assert.Equal(@"D:\Projetos\Private\GTerm", estado.Recentes[1].Referencia);
        Assert.Null(estado.Recentes[1].Quando);

        // o cia gravando no mesmo instante: quem lê fica com o que já tinha
        File.WriteAllText(arquivo, """{ "favoritos": [ "Fin""");
        Assert.Null(Cia.LerEstado(arquivo));
    }

    [Fact]
    public void GravarFavoritosDeixaORestoDoArquivoComoEstava()
    {
        var arquivo = Path.Combine(_raiz, "cia", "estado.json");
        Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
        File.WriteAllText(arquivo, """
            {
              "favoritos": [ "D:\\Projetos\\DBISAM\\Financeiro" ],
              "recentes": [ { "caminho": "D:\\Projetos\\Private\\GTerm", "modo": "memória" } ],
              "sessoes": { "Financeiro": "abc" }
            }
            """);

        Cia.GravarFavoritos(arquivo, new[] { @"D:\Projetos\Private\GTerm", @"D:\Projetos\DBISAM\Financeiro" });

        var texto = File.ReadAllText(arquivo);
        Assert.Contains("memória", texto); // acento legível, como o cia grava
        Assert.Contains("\"abc\"", texto);
        Assert.NotEqual(0xEF, File.ReadAllBytes(arquivo)[0]); // sem BOM
        Assert.False(File.Exists(arquivo + ".tmp"));

        var estado = Cia.LerEstado(arquivo)!;
        Assert.Equal(new[] { @"D:\Projetos\Private\GTerm", @"D:\Projetos\DBISAM\Financeiro" }, estado.Favoritos);
        Assert.Equal(@"D:\Projetos\Private\GTerm", Assert.Single(estado.Recentes).Referencia);
    }

    /// <summary>
    /// A mesma escolha do Get-UltimaSessao do cia-dash: a sessão mais recente que teve
    /// conversa, com o título que o usuário deu na frente do que o Claude gerou.
    /// </summary>
    [Fact]
    public void UltimaSessaoEAQueOCiaRetoma()
    {
        var pasta = @"D:\Projetos\DBISAM\Financeiro";
        var conta = Path.Combine(_raiz, ".claude");
        Assert.Null(Cia.UltimaSessao(pasta, conta));

        var dir = Path.Combine(conta, "projects", "D--Projetos-DBISAM-Financeiro");
        Directory.CreateDirectory(dir);
        void Sessao(string id, DateTime quando, params string[] linhas)
        {
            var arquivo = Path.Combine(dir, id + ".jsonl");
            File.WriteAllLines(arquivo, linhas);
            File.SetLastWriteTime(arquivo, quando);
        }

        var hoje = DateTime.Today;
        Sessao("antiga", hoje.AddDays(-3), """{"type":"ai-title","aiTitle":"Remessa"}""");
        Sessao("com-conversa", hoje.AddHours(-2),
            """{"type":"user","message":"oi"}""",
            """{"type":"ai-title","aiTitle":"Boleto do Sicoob"}""",
            """{"type":"custom-title","customTitle":"Ajuste no boleto"}""",
            new string('x', 2048));
        Sessao("aberta-e-fechada", hoje.AddHours(-1), """{"type":"user","message":"oi"}""");
        Sessao("cortada", hoje.AddMinutes(-30), """{"type":"last-prompt","lastPrompt":"continua""");

        var s = Cia.UltimaSessao(pasta, conta)!;
        Assert.Equal("com-conversa", s.Id);
        Assert.Equal("Ajuste no boleto", s.Titulo);
        Assert.Equal(hoje.AddHours(-2), s.Quando);
        Assert.Equal(2, s.KB);
        Assert.Equal(0, s.Contexto); // lida inteira, sem resposta do Claude

        // quem só quer saber qual é a sessão (o Continuar, o Enter) não paga a medida
        Assert.Equal(s with { Contexto = null }, Cia.UltimaSessao(pasta, conta, medirContexto: false));
    }

    // uma resposta do Claude no .jsonl, com o uso que ele grava
    private static string Resposta(long cache, bool subagente = false) =>
        $$$"""{"parentUuid":"x","isSidechain":{{{(subagente ? "true" : "false")}}},"message":{"model":"claude-opus-5-5","id":"m{{{cache}}}","type":"message","usage":{"input_tokens":5,"cache_creation_input_tokens":{{{cache}}},"cache_read_input_tokens":{{{cache}}},"output_tokens":10}},"type":"assistant"}""";

    /// <summary>
    /// O contexto que a sessão relê a cada turno, como o Get-ContextoDaSessao do cia-dash: o uso
    /// da última resposta, o postTokens de um /compact ainda sem resposta, sem os subagentes, e
    /// null quando o fim do arquivo não tem nenhum dos dois.
    /// </summary>
    [Fact]
    public void ContextoDaSessaoVemDaUltimaResposta()
    {
        Directory.CreateDirectory(_raiz);
        long? Contexto(params string[] linhas)
        {
            var arquivo = Path.Combine(_raiz, Guid.NewGuid() + ".jsonl");
            File.WriteAllLines(arquivo, linhas);
            return Cia.ContextoDaSessao(arquivo);
        }
        const string titulo = """{"type":"ai-title","aiTitle":"Teste"}""";

        Assert.Equal(40_005, Contexto(titulo, Resposta(90_000), Resposta(20_000)));
        Assert.Equal(7_862, Contexto(titulo, Resposta(150_000),
            """{"type":"system","subtype":"compact_boundary","compactMetadata":{"trigger":"manual","preTokens":300010,"postTokens":7862}}"""));
        Assert.Equal(50_005, Contexto(titulo, Resposta(25_000), Resposta(499, subagente: true)));
        Assert.Equal(0, Contexto(titulo, """{"type":"user","message":{"role":"user","content":"oi"}}"""));
        // a compactação automática também traz o postTokens, só que depois do que ela preservou
        Assert.Equal(14_803, Contexto(titulo, Resposta(380_000),
            """{"type":"system","subtype":"compact_boundary","compactMetadata":{"trigger":"auto","preTokens":771781,"durationMs":85861,"preservedSegment":{"headUuid":"d9e1","tailUuid":"862b"},"preservedMessages":{"uuids":["d9e1","862b"]},"postTokens":14803,"cumulativeDroppedTokens":1724228}}""",
            """{"type":"user","isCompactSummary":true,"message":{"role":"user","content":"resumo"}}"""));

        // uma resposta lá atrás e 5 MB de saída de ferramenta depois: não dá para medir
        Assert.Null(Contexto(titulo, Resposta(20_000), new string('x', 5 * 1024 * 1024)));
        // com 600 KB depois dela, a resposta está no trecho maior, que só lê o que faltava: a
        // linha cortada no começo do primeiro e o que vem antes
        Assert.Equal(40_005, Contexto(titulo, Resposta(20_000), new string('x', 600 * 1024)));
        Assert.Equal(40_005, Contexto(titulo, Resposta(20_000), new string('x', 300 * 1024), new string('y', 300 * 1024)));
        // a resposta cortada no começo do trecho lido não quebra a leitura: vale a do trecho maior
        var longa = $$$"""{"isSidechain":false,"message":{"content":"{{{new string('x', 600 * 1024)}}}","usage":{"input_tokens":5,"cache_creation_input_tokens":20000,"cache_read_input_tokens":20000}},"type":"assistant"}""";
        Assert.Equal(40_005, Contexto(longa));
    }

    /// <summary>As decisões do Open-CIA, uma por linha: é o que o Claude recebe na linha de comando.</summary>
    [Fact]
    public void AberturaDecididaComoOCia()
    {
        var agora = new DateTime(2026, 11, 9, 15, 0, 0);
        var pequena = new UltimaSessao("abc", agora.AddHours(-1), 120, "Boleto", 40_000);
        var grande = pequena with { KB = 500_000, Contexto = 300_000 };
        var deOntem = pequena with { Quando = agora.AddDays(-1) };
        var semMedida = pequena with { Contexto = null };
        UltimaSessao? NaoProcura() => throw new InvalidOperationException("a sessão não devia ser procurada");

        Assert.Equal(new Abertura("--resume abc", "retomada", ""), Cia.Decidir(null, true, () => pequena, agora));

        // de ontem, grande ou sem medida: sessão nova na skill, como o cia. A antiga fica guardada
        Assert.Equal(new Abertura("/retomar", "memória", ""), Cia.Decidir(null, false, () => grande, agora));
        Assert.Equal(new Abertura("/delphi-writer", "writer", ""), Cia.Decidir(null, true, () => deOntem, agora));
        Assert.Equal(new Abertura("/delphi-writer", "writer", ""), Cia.Decidir(null, true, () => semMedida, agora));

        // o -Continuar retoma mesmo assim. De propósito, diferente do cia: não compacta ao abrir,
        // é o botão da aba
        Assert.Equal(new Abertura("--resume abc", "retomada", ""), Cia.Decidir(Cia.ModoContinuar, false, () => grande, agora));
        Assert.Equal(new Abertura("--resume abc", "retomada", ""), Cia.Decidir(Cia.ModoContinuar, true, () => deOntem, agora));
        Assert.Equal(new Abertura("/retomar", "memória", ""), Cia.Decidir(Cia.ModoContinuar, false, () => null, agora));

        Assert.Equal(new Abertura("/delphi-writer", "writer", ""), Cia.Decidir(null, true, () => null));
        Assert.Equal(new Abertura("/retomar", "memória", ""), Cia.Decidir(null, false, () => null));
        Assert.Equal(new Abertura("/delphi-writer", "writer", ""), Cia.Decidir("-Novo", true, NaoProcura));
        Assert.Equal(new Abertura("\"/pedido 6529\"", "writer", "6529"), Cia.Decidir("6529", true, NaoProcura));
        Assert.Equal(new Abertura("/delphi-pr", "pr", ""), Cia.Decidir("-Pr", true, NaoProcura));
        Assert.Equal(new Abertura("", "limpo", ""), Cia.Decidir("-Limpo", false, NaoProcura));

        // o botão Notas: sessão nova na /gnotas, nas duas bases, sem retomar nada
        Assert.Equal(new Abertura("/gnotas", "gnotas", ""), Cia.Decidir(Cia.ModoNotas, false, NaoProcura));
        Assert.Equal(new Abertura("/gnotas", "gnotas", ""), Cia.Decidir(Cia.ModoNotas, true, NaoProcura));
    }

    /// <summary>
    /// A nota do projeto no caderno Projetos do GNotas: os itens são as linhas "- " na margem, o
    /// recuado é detalhe deles, e o ✅ (ou o [x] de tarefa) marca o feito. O ";" do fim, que o
    /// usuário põe, não entra no texto.
    /// </summary>
    [Fact]
    public void ItensDaNotaDoGNotas()
    {
        var itens = GNotas.Itens(
            "## Melhorias\r\n" +
            "- Melhorar o design dos botões;\r\n" +
            "  - O ícone se sobrepõe;\r\n" +
            "  - ![](../anexos/gterm-1.png);\r\n" +
            "- ✅ Campo de busca compacto;\r\n" +
            "- [x] Tarefa feita\r\n" +
            "- [ ] Tarefa por fazer\r\n" +
            "texto solto\r\n" +
            "-  \r\n" +
            "## Bugs\r\n" +
            "* Abre sem cursor\r\n");

        Assert.Equal(new[]
        {
            new ItemDaNota("Melhorias", "Melhorar o design dos botões", false),
            new ItemDaNota("Melhorias", "Campo de busca compacto", true),
            new ItemDaNota("Melhorias", "Tarefa feita", true),
            new ItemDaNota("Melhorias", "Tarefa por fazer", false),
            new ItemDaNota("Bugs", "Abre sem cursor", false),
        }, itens);
        Assert.Empty(GNotas.Itens("## Melhorias\n  \n## Bugs"));
    }

    /// <summary>
    /// A nota é a do nome da pasta do projeto, sem diferença de maiúsculas, no caderno Projetos.
    /// Nos testes, sem pasta no workspace, nunca chega ao GNotas do usuário.
    /// </summary>
    [Fact]
    public void NotaDoProjetoPeloNome()
    {
        var pasta = Directory.CreateTempSubdirectory("gterm-gnotas-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(pasta, GNotas.Caderno));
            var arquivo = Path.Combine(pasta, GNotas.Caderno, "Windock.md");
            File.WriteAllText(arquivo, "## Melhorias\n- Um\n- ✅ Dois\n");

            Assert.Equal(arquivo, GNotas.NotaDo(pasta, "WinDock"));
            Assert.Null(GNotas.NotaDo(pasta, "GTerm"));
            Assert.Null(GNotas.NotaDo(null, "WinDock"));
            Assert.Null(GNotas.NotaDo(Path.Combine(pasta, "nao-existe"), "WinDock"));

            var nota = GNotas.Ler(arquivo)!;
            Assert.Equal(1, nota.Pendentes);
            Assert.Equal(1, nota.Feitos);

            Assert.Equal(pasta, GNotas.Pasta(pasta));
            Assert.Null(GNotas.Pasta(""));
            Assert.StartsWith(Path.GetTempPath(), new Workspace().PastaDoGNotas, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }

    [Fact]
    public void RegraDeRetomarETokens()
    {
        var agora = new DateTime(2026, 11, 9, 0, 30, 0);
        var s = new UltimaSessao("abc", agora.AddMinutes(-10), 10, "x", Cia.LimiteParaRetomar - 1);
        Assert.True(Cia.Retomavel(s, agora));
        Assert.False(Cia.Retomavel(s with { Contexto = Cia.LimiteParaRetomar }, agora));
        Assert.False(Cia.Retomavel(s with { Quando = agora.AddHours(-1) }, agora)); // 23:30 de ontem
        Assert.False(Cia.Retomavel(s with { Contexto = null }, agora));

        Assert.Equal("850 tokens", Cia.Tokens(850));
        Assert.Equal("150 mil tokens", Cia.Tokens(149_600));
        // a dica do botão de abrir diz o limite da regra, não um número escrito à mão
        Assert.Contains("menos de " + Cia.Tokens(Cia.LimiteParaRetomar) + " de contexto", ProjetoViewModel.DicaDeAbrir);
    }

    /// <summary>
    /// O Enter depois de sair do Claude volta à sessão que estava no terminal: a gravada depois de
    /// ele subir, ou a que ele subiu retomando. Sem nenhuma, abre como o cia, e não a última do
    /// projeto, que pode ser antiga e enorme.
    /// </summary>
    [Fact]
    public void EnterVoltaASessaoQueEstavaNoTerminal()
    {
        var subida = new DateTime(2026, 11, 12, 10, 0, 0);
        var usada = new UltimaSessao("aaaa-1111", subida.AddMinutes(5), 300, "Boleto");
        var antiga = new UltimaSessao("bbbb-2222", subida.AddDays(-3), 90_000, "Remessa");

        // conversou nela: é a última, e foi gravada depois da subida
        Assert.Equal("conversa:aaaa-1111", Cia.ModoDoEnter(usada, subida, null));
        Assert.Equal("conversa:aaaa-1111", Cia.ModoDoEnter(usada, subida, "cccc-3333")); // trocou de conversa lá dentro
        // retomou uma conversa e saiu sem digitar: ela mesma, e não a última do projeto
        Assert.Equal("conversa:cccc-3333", Cia.ModoDoEnter(antiga, subida, "cccc-3333"));
        // abriu sem skill e saiu: nada estava ali
        Assert.Null(Cia.ModoDoEnter(antiga, subida, null));
        Assert.Null(Cia.ModoDoEnter(null, subida, null));

        // e o modo que sai daqui é o --resume dela, de qualquer tamanho
        Assert.Equal(new Abertura("--resume aaaa-1111", "retomada", ""),
            Cia.Decidir(Cia.ModoDoEnter(usada, subida, null), true, () => throw new InvalidOperationException()));
        Assert.Equal("aaaa-1111", new Abertura("--resume aaaa-1111", "retomada", "").Retomada);
        Assert.Null(new Abertura("/retomar", "memória", "").Retomada);
        Assert.Null(new Abertura("", "limpo", "").Retomada);
    }

    [Fact]
    public void ClaudeDoPathOuDoInstaladorNativo()
    {
        var existe = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"C:\b\claude.exe", @"C:\Users\x\.local\bin\claude.exe",
        };
        Assert.Equal(@"C:\b\claude.exe", Cia.Executavel(existe.Contains, @"C:\a; C:\b", @"C:\Users\x"));
        Assert.Equal(@"C:\Users\x\.local\bin\claude.exe", Cia.Executavel(existe.Contains, @"C:\a", @"C:\Users\x"));
        Assert.Null(Cia.Executavel(existe.Contains, @"C:\a", @"C:\Users\y"));
    }

    /// <summary>Como o cia-dash -Registrar: na frente, um por pasta (ou nome, no formato antigo), oito no máximo.</summary>
    [Fact]
    public void RecenteVaiParaAFrenteComoOCiaGrava()
    {
        var arquivo = Path.Combine(_raiz, "estado.json");
        var antigos = string.Join(",\n", Enumerable.Range(1, 8).Select(i =>
            $$"""{ "caminho": "D:\\Projetos\\DBISAM\\M{{i}}", "nome": "M{{i}}", "quando": "", "pedido": "", "modo": "writer" }"""));
        File.WriteAllText(arquivo, $$"""
            {
              "favoritos": [ "D:\\Projetos\\DBISAM\\Financeiro" ],
              "recentes": [
                { "nome": "Financeiro", "quando": "", "pedido": "", "modo": "writer" },
                { "caminho": "d:\\projetos\\dbisam\\FINANCEIRO", "nome": "Financeiro", "quando": "", "pedido": "", "modo": "pr" },
                {{antigos}}
              ],
              "sessoes": { "Financeiro": "abc" }
            }
            """);

        Cia.RegistrarRecente(arquivo, @"D:\Projetos\DBISAM\Financeiro", "6529", "writer", new DateTime(2026, 10, 27, 15, 30, 0));

        var estado = Cia.LerEstado(arquivo)!;
        Assert.Equal(8, estado.Recentes.Count);
        Assert.Equal(new Recente(@"D:\Projetos\DBISAM\Financeiro", new DateTime(2026, 10, 27, 15, 30, 0), "6529", "writer"),
            estado.Recentes[0]);
        Assert.Equal(new[] { "M1", "M2", "M3", "M4", "M5", "M6", "M7" },
            estado.Recentes.Skip(1).Select(r => Path.GetFileName(r.Referencia)));
        Assert.Equal(new[] { @"D:\Projetos\DBISAM\Financeiro" }, estado.Favoritos);
        Assert.Contains("\"abc\"", File.ReadAllText(arquivo));
    }

    [Fact]
    public void QuandoETamanhoComoNoCia()
    {
        var agora = new DateTime(2026, 10, 27, 15, 0, 0);
        Assert.Equal("agora", Cia.Quando(agora.AddSeconds(-30), agora));
        Assert.Equal("há 50 min", Cia.Quando(agora.AddMinutes(-50), agora));
        Assert.Equal("há 6 h", Cia.Quando(new DateTime(2026, 10, 27, 9, 0, 0), agora));
        Assert.Equal("ontem", Cia.Quando(new DateTime(2026, 10, 26, 23, 0, 0), agora));
        Assert.Equal("há 7 dias", Cia.Quando(new DateTime(2026, 10, 20, 8, 0, 0), agora));
        Assert.Equal("01/09/2026", Cia.Quando(new DateTime(2026, 9, 1, 8, 0, 0), agora));
        Assert.Equal("340 KB", Cia.Tamanho(340));
        Assert.Equal("1,3 MB", Cia.Tamanho(1300));
    }

    /// <summary>
    /// O quadro do projeto, como o Get-GitInfo do cia-dash lê: o branch, o que falta mandar
    /// e receber, os arquivos alterados (novos contam) e o último commit.
    /// </summary>
    [Fact]
    public void GitDoProjetoComoOCiaMostra()
    {
        var lido = Cia.LerGit("""
            # branch.oid 0123456789abcdef
            # branch.head develop
            # branch.upstream origin/develop
            # branch.ab +2 -1
            1 .M N... 100644 100644 100644 aaa bbb Financeiro.pas
            ? Novo.pas

            """, "1761660000\tMerge pull request #1 from bmsoft\n");
        Assert.Equal(new InfoDoGit(true, false, "develop", 2, 2, 1,
            DateTimeOffset.FromUnixTimeSeconds(1761660000).LocalDateTime, "Merge pull request #1 from bmsoft"), lido);
        Assert.Equal(new InfoDoGit(true, false, "(detached)", 0, 0, 0, null, ""),
            Cia.LerGit("# branch.oid (initial)\n# branch.head (detached)\n", null));

        // pasta sem .git nem chama o git
        Assert.Same(InfoDoGit.SemGit, Cia.Git(_raiz));

        // um repositório de verdade, com um commit e uma alteração
        var repo = Directory.CreateDirectory(Path.Combine(_raiz, "repo")).FullName;
        bool Git(params string[] argumentos)
        {
            var info = new ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "-C", repo, "-c", "user.name=Teste", "-c", "user.email=teste@gterm" }.Concat(argumentos))
                info.ArgumentList.Add(a);
            try
            {
                using var git = Process.Start(info)!;
                git.WaitForExit();
                return git.ExitCode == 0;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }
        if (!Git("init", "-b", "principal")) return; // sem o git instalado não há o que testar
        File.WriteAllText(Path.Combine(repo, "a.txt"), "1");
        Assert.True(Git("add", "."));
        Assert.True(Git("commit", "-m", "Primeiro commit"));
        File.WriteAllText(Path.Combine(repo, "a.txt"), "2");

        var git = Cia.Git(repo);
        Assert.Equal("principal", git.Branch);
        Assert.Equal(1, git.Alterados);
        Assert.Equal("Primeiro commit", git.Mensagem);
        Assert.InRange(git.Commit!.Value, DateTime.Now.AddMinutes(-5), DateTime.Now.AddMinutes(1));
    }
}

/// <summary>Conversas do Claude numa conta de teste, gravadas como o Claude grava.</summary>
internal static class ContaDeTeste
{
    private static string Json(string texto) => System.Text.Json.JsonSerializer.Serialize(texto);

    /// <summary>O cwd e o branch no começo, o título no fim. Devolve o id.</summary>
    /// <param name="linhas">No lugar do título: as linhas depois da primeira.</param>
    public static string Conversa(string conta, string pasta, string? titulo, DateTime quando, string? id = null,
        params string[] linhas)
    {
        id ??= Guid.NewGuid().ToString();
        var dir = Path.Combine(conta, "projects", SessoesDoClaude.Chave(pasta));
        Directory.CreateDirectory(dir);
        var arquivo = Path.Combine(dir, id + ".jsonl");
        File.WriteAllLines(arquivo, new[]
        {
            """{"type":"user","cwd":""" + Json(pasta) + ""","gitBranch":"develop","message":"oi"}""",
        }.Concat(titulo is null ? linhas : new[] { """{"type":"ai-title","aiTitle":""" + Json(titulo) + "}" }));
        File.SetLastWriteTime(arquivo, quando);
        return id;
    }
}

/// <summary>
/// As conversas do Claude como o cl (Modules\claude-sessoes.ps1) lê: título e branch pelo fim
/// do arquivo, a pasta de origem pelo começo, as favoritas no estado-cl.json dele.
/// </summary>
public class SessoesTests : IDisposable
{
    private readonly string _raiz = Directory.CreateTempSubdirectory("gterm-cl-").FullName;
    private string Conta => Path.Combine(_raiz, ".claude");

    public void Dispose()
    {
        try { Directory.Delete(_raiz, true); } catch (IOException) { }
    }

    /// <summary>
    /// O que é da conversa na conta, só o que existe e o transcript primeiro. Id que não é uuid
    /// não leva nada: vazio, apontaria para a pasta file-history de todas.
    /// </summary>
    [Fact]
    public void RastrosDaConversa()
    {
        var pasta = @"D:\Projetos\DBISAM\Notas";
        var chave = SessoesDoClaude.Chave(pasta);
        var id = ContaDeTeste.Conversa(Conta, pasta, "Boleto", DateTime.Now);
        var s = new SessaoDoClaude(id, "Boleto", DateTime.Now, 1, "", pasta, chave);
        var transcript = Path.Combine(Conta, "projects", chave, id + ".jsonl");
        Assert.Equal(new[] { transcript }, SessoesDoClaude.Rastros(Conta, s));

        var historico = Path.Combine(Conta, "file-history", id);
        Directory.CreateDirectory(historico);
        Assert.Equal(new[] { transcript, historico }, SessoesDoClaude.Rastros(Conta, s));

        Assert.Empty(SessoesDoClaude.Rastros(Conta, s with { Id = "" }));
        Assert.Empty(SessoesDoClaude.Rastros(Conta, s with { Id = ".." }));
    }

    [Fact]
    public void ConversasComoOClLe()
    {
        var notas = @"D:\Projetos\DBISAM\Notas";
        var agora = DateTime.Now;
        string Conversa(string id, int minutos, params string[] linhas) =>
            ContaDeTeste.Conversa(Conta, notas, null, agora.AddMinutes(-minutos), id, linhas);

        // o título do usuário vence o gerado, e o último gerado vence o primeiro; o branch é o
        // último, e HEAD (sem branch) não conta
        Conversa("personalizada", 10,
            """{"type":"ai-title","aiTitle":"Gerado"}""",
            """{"type":"custom-title","customTitle":"Do usuário"}""",
            """{"type":"ai-title","aiTitle":"Gerado depois"}""",
            """{"type":"user","gitBranch":"HEAD"}""");
        // aspas e acentos escapados, e quebra de linha vira espaço
        Conversa("escapada", 20, """{"type":"ai-title","aiTitle":"Ajuste \"r\u00e1pido\"\nno boleto"}""");
        // aberta e fechada sem conversa: o /resume esconde
        Conversa("sem-conversa", 5);
        // o título longe do fim: não está nos últimos 256 KB, está nos 4 MB
        Conversa("grande", 30, """{"type":"ai-title","aiTitle":"Achada nos 4 MB"}""",
            "{\"type\":\"assistant\",\"texto\":\"" + new string('x', 300 * 1024) + "\"}");
        // a linha final pela metade (o Claude gravando): vale a anterior completa
        Conversa("cortada", 40, """{"type":"last-prompt","lastPrompt":"antes"}""",
            """{"type":"last-prompt","lastPrompt":"pela met""");

        // aberta numa pasta e depois um cd: a origem é a que gera a chave da pasta
        var outra = ContaDeTeste.Conversa(Conta, notas, null, agora.AddMinutes(-50), "outra-pasta",
            """{"type":"user","cwd":"D:\\Projetos\\Outra"}""", """{"type":"last-prompt","lastPrompt":"continua"}""");
        var arquivo = Path.Combine(Conta, "projects", SessoesDoClaude.Chave(notas), outra + ".jsonl");
        File.WriteAllLines(arquivo, new[] { """{"type":"user","cwd":"D:\\Projetos\\Outra"}""" }.Concat(File.ReadAllLines(arquivo)));
        File.SetLastWriteTime(arquivo, agora.AddMinutes(-50));

        // um job em segundo plano: a pasta tem os 8 primeiros caracteres do id
        Directory.CreateDirectory(Path.Combine(Conta, "jobs", "escapada"));
        File.WriteAllText(Path.Combine(Conta, "jobs", "escapada", "state.json"), "{}");

        var leitor = new SessoesDoClaude();
        var lista = leitor.Listar(Conta);
        Assert.Equal(new[] { "personalizada", "escapada", "grande", "cortada", "outra-pasta" }, lista.Select(s => s.Id));
        Assert.Equal(new[] { "Do usuário", "Ajuste \"rápido\" no boleto", "Achada nos 4 MB", "antes", "continua" },
            lista.Select(s => s.Titulo));
        Assert.Equal("", lista[0].Branch);
        Assert.Equal("develop", lista[1].Branch);
        Assert.All(lista, s => Assert.Equal(notas, s.Pasta));
        Assert.All(lista, s => Assert.Equal("D--Projetos-DBISAM-Notas", s.Chave));
        Assert.True(lista[1].Bg);
        Assert.False(lista[0].Bg);
        Assert.All(lista, s => Assert.False(s.Aberta)); // nenhum claude.exe com elas

        // só o arquivo que mudou é lido de novo
        File.AppendAllLines(Path.Combine(Conta, "projects", "D--Projetos-DBISAM-Notas", "personalizada.jsonl"),
            new[] { """{"type":"custom-title","customTitle":"Renomeada"}""" });
        Assert.Equal("Renomeada", leitor.Listar(Conta).Single(s => s.Id == "personalizada").Titulo);

        // aberta: o sessions\<pid>.json do Claude, com o processo vivo
        Directory.CreateDirectory(Path.Combine(Conta, "sessions"));
        File.WriteAllText(Path.Combine(Conta, "sessions", "4242.json"), """{"pid":4242,"sessionId":"escapada"}""");
        File.WriteAllText(Path.Combine(Conta, "sessions", "4343.json"), """{"pid":4343,"sessionId":"grande"}""");
        Assert.Equal(new Dictionary<string, int> { ["escapada"] = 4242 }, SessoesDoClaude.Abertas(Conta, pid => pid == 4242));

        // a sessão que o cia retoma usa a mesma leitura: a mais nova com conversa
        Assert.Equal("personalizada", Cia.UltimaSessao(notas, Conta)!.Id);
        Assert.Equal("Renomeada", Cia.UltimaSessao(notas, Conta)!.Titulo);
    }

    /// <summary>Como o cl -f: a nova favorita entra na frente, e o resto do arquivo fica.</summary>
    [Fact]
    public void FavoritasSaoAsDoCl()
    {
        var arquivo = Path.Combine(_raiz, "estado-cl.json");
        Assert.Empty(SessoesDoClaude.LerFavoritas(arquivo)!);

        File.WriteAllText(arquivo, """{ "favoritas": "antiga", "outra": 1 }""");
        Assert.True(SessoesDoClaude.TrocarFavorita(arquivo, "nova"));
        Assert.Equal(new[] { "nova", "antiga" }, SessoesDoClaude.LerFavoritas(arquivo));
        Assert.Contains("\"outra\": 1", File.ReadAllText(arquivo));

        Assert.False(SessoesDoClaude.TrocarFavorita(arquivo, "antiga"));
        Assert.Equal(new[] { "nova" }, SessoesDoClaude.LerFavoritas(arquivo));

        // o cl gravando no mesmo instante: quem lê fica com o que já tinha
        File.WriteAllText(arquivo, """{ "favoritas": [ "no""");
        Assert.Null(SessoesDoClaude.LerFavoritas(arquivo));
    }

    [Fact]
    public void QuandoTamanhoEDiaComoNoCl()
    {
        var agora = new DateTime(2026, 10, 28, 15, 0, 0);
        Assert.Equal("há 40 min", SessoesDoClaude.Quando(agora.AddMinutes(-40), agora));
        Assert.Equal("há 6 h", SessoesDoClaude.Quando(new DateTime(2026, 10, 28, 9, 0, 0), agora));
        Assert.Equal("ontem 14:32", SessoesDoClaude.Quando(new DateTime(2026, 10, 27, 14, 32, 0), agora));
        Assert.Equal("25/10 09:15", SessoesDoClaude.Quando(new DateTime(2026, 10, 25, 9, 15, 0), agora));
        Assert.Equal("340 KB", SessoesDoClaude.Tamanho(340 * 1024));
        Assert.Equal("23,4 MB", SessoesDoClaude.Tamanho((long)(23.4 * 1024 * 1024)));
        Assert.Equal("1,8 GB", SessoesDoClaude.Tamanho((long)(1.8 * 1024 * 1024 * 1024)));
        Assert.Equal("Hoje", SessoesDoClaude.Dia(agora.AddHours(-3), agora));
        Assert.Equal("Ontem", SessoesDoClaude.Dia(new DateTime(2026, 10, 27, 23, 0, 0), agora));
        Assert.Equal("Esta semana", SessoesDoClaude.Dia(new DateTime(2026, 10, 22, 8, 0, 0), agora));
        Assert.Equal("Mais antigas", SessoesDoClaude.Dia(new DateTime(2026, 10, 21, 8, 0, 0), agora));
        Assert.Equal(new Abertura("--resume 8a73b8c7-ba5f", "retomada", ""),
            Cia.Decidir(Cia.ModoConversa + "8a73b8c7-ba5f", true, () => throw new InvalidOperationException()));
    }
}

/// <summary>Tudo que grava o workspace fica nesta classe: dentro dela o xunit roda em série.</summary>
public class JanelaTests : IDisposable
{
    private readonly string _raiz = Directory.CreateTempSubdirectory("gterm-proj-").FullName;

    private string Bmsoft => Path.Combine(_raiz, "DBISAM");
    private string Particular => Path.Combine(_raiz, "Private");
    private string Estado => Path.Combine(_raiz, "cia", "estado.json");
    private string Financeiro => Path.Combine(Bmsoft, "Financeiro");
    private string Notas => Path.Combine(Bmsoft, "Notas");
    private string PastaDoGTerm => Path.Combine(Particular, "GTerm");
    private string ContaDoClaude => Path.Combine(_raiz, ".claude");
    private string EstadoDoCl => Path.Combine(_raiz, "cia", "estado-cl.json");
    private string Solto => Path.Combine(_raiz, "Solto");

    public JanelaTests() => File.Delete(WorkspaceStore.FilePath);

    public void Dispose()
    {
        try { Directory.Delete(_raiz, true); } catch (IOException) { }
    }

    /// <summary>
    /// Duas bases como as do cia: Financeiro e Notas na da BMSoft, GTerm na Private.
    /// Financeiro é favorito e Notas foi aberto há pouco pelo cia, com pedido. Shell cmd e o
    /// cia trocado por um echo: nenhum teste chama o cia nem o Claude de verdade.
    /// </summary>
    private Workspace Montar()
    {
        void Projeto(string pasta, string arquivo)
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, arquivo), "");
        }
        Projeto(Financeiro, "Financeiro.dpr");
        Projeto(Notas, "Notas.dproj");
        Projeto(PastaDoGTerm, "GTerm.sln");
        File.WriteAllText(Path.Combine(Notas, "CLAUDE.md"), "");

        Directory.CreateDirectory(Path.GetDirectoryName(Estado)!);
        File.WriteAllText(Estado, $$"""
            {
              "favoritos": [ {{Json(Financeiro)}} ],
              "recentes": [
                { "caminho": {{Json(Notas)}}, "nome": "Notas", "quando": "{{DateTime.Now.AddMinutes(-20):s}}", "pedido": "6529", "modo": "writer" }
              ],
              "sessoes": { "Financeiro": "abc" }
            }
            """);

        var ws = new Workspace
        {
            Bases = new() { Bmsoft, Particular },
            EstadoDoCia = Estado,
            EstadoDoCl = EstadoDoCl,
            ContaDasSessoes = ContaDoClaude,
            Shell = "cmd",
            Claude = "cmd.exe /k echo",
            UltimaPasta = Financeiro,
        };
        WorkspaceStore.Save(ws);
        return ws;
    }

    private static string Json(string texto) => System.Text.Json.JsonSerializer.Serialize(texto);

    private static async Task<bool> Esperar(Func<bool> condicao)
    {
        var relogio = Stopwatch.StartNew();
        do
        {
            await Task.Delay(100);
            Dispatcher.UIThread.RunJobs();
        } while (!condicao() && relogio.Elapsed < TimeSpan.FromSeconds(20));
        return condicao();
    }

    private static string Tela(TerminalSessao s) =>
        string.Join("\n", Enumerable.Range(0, s.Modelo.Terminal.Rows).Select(i => s.Modelo.Terminal.Engine.GetLine(i)));

    // a janela também lê sozinha, e uma leitura pedida no meio de outra volta sem ler nada
    private static async Task LerRevisoes(MainViewModel vm)
    {
        Assert.True(await Esperar(() => !vm.LendoRevisoes));
        await vm.LerRevisoesAsync();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task LerMarcas(MainViewModel vm)
    {
        Assert.True(await Esperar(() => !vm.LendoRevisoes));
        await vm.LerRevisoesDosProjetosAsync();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Foto(TopLevel janela, string nome)
    {
        if (Environment.GetEnvironmentVariable("GTERM_SHOTS") is not { Length: > 0 } shots) return;
        Directory.CreateDirectory(shots);
        using var frame = janela.CaptureRenderedFrame();
        frame?.Save(Path.Combine(shots, nome));
    }

    private static string[] Titulos(MainViewModel vm) => vm.Linhas.OfType<GrupoDaArvore>().Select(g => g.Titulo).ToArray();

    private static string[] Nomes(MainViewModel vm, string grupo) =>
        vm.Linhas.OfType<LinhaDoProjeto>().Where(l => l.Grupo == grupo).Select(l => l.Projeto.Nome).ToArray();

    private static ProjetoViewModel Projeto(MainViewModel vm, string nome) => vm.Projetos.Single(p => p.Nome == nome);

    /// <summary>Os textos à vista no quadro do projeto parado, ou no da conversa escolhida.</summary>
    private static List<string?> Quadro(Window janela) => janela.GetVisualDescendants().OfType<Border>()
        .Single(b => b.Classes.Contains("quadro") && b.IsEffectivelyVisible)
        .GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    [Fact]
    public void WorkspaceVoltaComoFoiGravado()
    {
        var ws = Montar();
        var lido = WorkspaceStore.Load();

        Assert.Equal(ws.Bases, lido.Bases);
        Assert.Equal(Estado, lido.EstadoDoCia);
        Assert.Equal("cmd.exe /k echo", lido.Claude);
        Assert.Equal("cmd", lido.Shell);
        Assert.Equal(Financeiro, lido.UltimaPasta);
        Assert.Null(lido.Recolhidos);
        Assert.StartsWith(Path.GetTempPath(), WorkspaceStore.FilePath, StringComparison.OrdinalIgnoreCase);

        // workspace novo dos testes nunca aponta para o cia de verdade
        Assert.Empty(new Workspace().Bases);
        Assert.StartsWith(Path.GetTempPath(), new Workspace().EstadoDoCia, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A etiqueta com a contagem do grupo tem a mesma largura com um algarismo e com dois (a do
    /// 2 saía menor que a do 54, nota do GNotas), e os nomes dos grupos começam todos no mesmo lugar.
    /// </summary>
    [AvaloniaFact]
    public void EtiquetasDosGruposDoMesmoTamanho()
    {
        Montar();
        for (var i = 1; i <= 10; i++)
        {
            Directory.CreateDirectory(Path.Combine(Bmsoft, "Modulo" + i));
            File.WriteAllText(Path.Combine(Bmsoft, "Modulo" + i, "Modulo.dpr"), "");
        }
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(12, vm.Linhas.OfType<GrupoDaArvore>().Single(g => g.Titulo == "DBISAM").Contagem);

            var etiquetas = janela.GetVisualDescendants().OfType<Grid>().Where(g => g.Name == "EtiquetaDaContagem").ToList();
            Assert.Equal(4, etiquetas.Count);
            Assert.Single(etiquetas.Select(e => e.Bounds.Width).Distinct());
            var nomes = janela.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.DataContext is GrupoDaArvore g && t.Text == g.Titulo).ToList();
            Assert.Equal(4, nomes.Count);
            Assert.Single(nomes.Select(t => t.TranslatePoint(default, janela)!.Value.X).Distinct());
            Foto(janela, "grupos.png");
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// A janela de verdade, com a árvore populada: erro de binding só aparece quando o
    /// template é construído. A árvore é a do cia (Favoritos, Recentes e as bases, estas
    /// recolhidas), o último projeto volta selecionado e parado, e nada roda até o usuário
    /// mandar abrir. Abrir sobe o Claude direto, grava o recente e põe o projeto em Abertos.
    /// </summary>
    [AvaloniaFact]
    public async Task ArvoreDoCiaEOClaudeSoAbreNoBotao()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(new[] { "Favoritos", "Recentes", "DBISAM", "Private" }, Titulos(vm));
            Assert.Equal(new[] { "Financeiro" }, Nomes(vm, MainViewModel.GrupoFavoritos));
            Assert.Equal("1", vm.Linhas.OfType<LinhaDoProjeto>().Single().Extra); // o [1] do cia: Ctrl+1
            Assert.Equal(5, janela.GetVisualDescendants().OfType<ListBoxItem>().Count());
            Assert.Equal(3, vm.Projetos.Count);

            var financeiro = vm.Selecionado!;
            Assert.Equal("Financeiro", financeiro.Nome);
            Assert.Same(financeiro, (vm.LinhaSelecionada as LinhaDoProjeto)?.Projeto);
            Assert.True(vm.MostrarParado);
            Assert.Null(vm.Aviso);
            Assert.False(vm.HaTerminalRodando);
            Assert.Empty(vm.Sessoes);
            Assert.True(financeiro.EhDaBmsoft);
            Assert.False(Projeto(vm, "GTerm").EhDaBmsoft);
            Assert.Equal(Cia.Icone("csharp").Glifo, Projeto(vm, "GTerm").Icone);

            // sem sessão do Claude nesta pasta: o botão diz o que o cia vai fazer
            Assert.True(await Esperar(() => financeiro.SessaoLida));
            Assert.Equal("Abrir o Claude", financeiro.RotuloDeAbrir);
            Assert.Contains("/delphi-writer", financeiro.TextoDaSessao);

            // e o quadro do cia: sem git, sem CLAUDE.md, nunca aberto
            Assert.True(await Esperar(() => financeiro.GitLido));
            Assert.Equal("Delphi", financeiro.Tipo);
            Dispatcher.UIThread.RunJobs();
            var quadro = Quadro(janela);
            Assert.Contains("sem git", quadro);
            Assert.Contains("não", quadro);
            Assert.DoesNotContain("carregando…", quadro);
            Assert.DoesNotContain("limpo", quadro);
            Assert.False(financeiro.TemSessao);
            Assert.False(financeiro.TemAbertura);

            // o tipo é relido com o quadro: a pasta que nasce vazia e ganha o projeto depois
            var mudou = Projeto(vm, "GTerm");
            var dpr = Path.Combine(PastaDoGTerm, "GTerm.dpr");
            File.WriteAllText(dpr, "");
            await vm.CarregarQuadroAsync(mudou);
            Assert.Equal(Cia.Icone("delphi").Glifo, mudou.Icone);
            Assert.Equal("Delphi", mudou.Tipo);
            File.Delete(dpr);
            await vm.CarregarQuadroAsync(mudou);
            Assert.Equal(Cia.Icone("csharp").Glifo, mudou.Icone);

            // a pesquisa, compacta (28), fica no meio da faixa da altura do cabeçalho do cartão do
            // terminal (32), ao lado; os botões redondos ao lado dela têm a altura dela. Os outros
            // jeitos de abrir são pílulas de 24, como Projetos e Sessões em cima, e a escolhida é a acesa
            double Topo(Visual v) => v.TranslatePoint(default, janela)!.Value.Y;
            double Esquerda(Visual v) => v.TranslatePoint(default, janela)!.Value.X;
            var linhaDaPesquisa = janela.FindControl<Grid>("LinhaDaPesquisa")!;
            var caixa = janela.FindControl<TextBox>("CaixaDoFiltro")!;
            Assert.Equal(Topo(janela.FindControl<Border>("Cartao")!), Topo(linhaDaPesquisa));
            Assert.Equal(32, linhaDaPesquisa.Bounds.Height);
            Assert.Equal(28, caixa.Bounds.Height);
            Assert.Equal(Topo(linhaDaPesquisa) + 2, Topo(caixa));
            List<Button> Pilulas() => janela.GetVisualDescendants().OfType<Button>()
                .Where(b => b.IsEffectivelyVisible && (b.Classes.Contains("pilula") || b.Classes.Contains("aba")))
                .ToList();
            Assert.Equal(9, Pilulas().Count(b => b.Classes.Contains("pilula"))); // com as do Consumo e dos Agentes, no canto
            var projetos = Pilulas().Single(b => b.Command == vm.VerProjetosCommand);
            var sessoes = Pilulas().Single(b => b.Command == vm.VerSessoesCommand);
            Assert.DoesNotContain("apagada", projetos.Classes);
            Assert.Contains("apagada", sessoes.Classes);
            Assert.All(Pilulas().Where(b => b.Parent != linhaDaPesquisa), b => Assert.Equal(24, b.Bounds.Height));
            Assert.All(Pilulas().Where(b => b.Parent == linhaDaPesquisa), b => Assert.Equal(28, b.Bounds.Height));

            // Projetos e Sessões do mesmo tamanho, de ponta a ponta da pesquisa embaixo
            Assert.Equal(projetos.Bounds.Size, sessoes.Bounds.Size);
            Assert.Equal(Esquerda(linhaDaPesquisa), Esquerda(projetos));
            Assert.Equal(Esquerda(linhaDaPesquisa) + linhaDaPesquisa.Bounds.Width, Esquerda(sessoes) + sessoes.Bounds.Width, 1);
            Foto(janela, "arvore.png");

            // o recente mostra quando e o pedido; a base aberta mostra os projetos dela
            vm.Linhas.OfType<GrupoDaArvore>().Single(g => g.Titulo == "Recentes").AlternarCommand.Execute(null);
            vm.Linhas.OfType<GrupoDaArvore>().Single(g => g.Titulo == "DBISAM").AlternarCommand.Execute(null);
            Assert.Equal(new[] { "Notas" }, Nomes(vm, MainViewModel.GrupoRecentes));
            Assert.Equal("há 20 min #6529", vm.Linhas.OfType<LinhaDoProjeto>().Single(l => l.Grupo == MainViewModel.GrupoRecentes).Extra);
            Assert.Equal(new[] { "Financeiro", "Notas" }, Nomes(vm, "base:" + Bmsoft));
            Assert.Equal(new[] { "base:" + Particular }, WorkspaceStore.Load().Recolhidos);
            Dispatcher.UIThread.RunJobs();
            Foto(janela, "arvore-aberta.png");

            // a estrela da linha favorita, ou tira dos favoritos, sem abrir o menu: cheia nos
            // favoritos, em qualquer grupo em que o projeto apareça
            Button Estrela(string grupo, string nome) => janela.GetVisualDescendants().OfType<Button>().Single(b =>
                b.Classes.Contains("estrela") && b.DataContext is LinhaDoProjeto l && l.Grupo == grupo && l.Projeto.Nome == nome);
            Assert.Contains("favorito", Estrela(MainViewModel.GrupoFavoritos, "Financeiro").Classes);
            Assert.Contains("favorito", Estrela("base:" + Bmsoft, "Financeiro").Classes);
            var estrelaDasNotas = Estrela("base:" + Bmsoft, "Notas");
            Assert.DoesNotContain("favorito", estrelaDasNotas.Classes);

            // a cheia fica à vista sem o mouse em cima; a vazada só na linha do mouse e na escolhida
            Assert.Equal(1, Estrela("base:" + Bmsoft, "Financeiro").Opacity);
            Assert.Equal(0, estrelaDasNotas.Opacity);
            estrelaDasNotas.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "Financeiro", "Notas" }, Nomes(vm, MainViewModel.GrupoFavoritos));
            Assert.Contains("favorito", Estrela("base:" + Bmsoft, "Notas").Classes);
            Assert.Equal("Tirar dos favoritos", ToolTip.GetTip(Estrela(MainViewModel.GrupoFavoritos, "Notas")));
            Estrela(MainViewModel.GrupoFavoritos, "Notas").Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "Financeiro" }, Nomes(vm, MainViewModel.GrupoFavoritos));
            Assert.Equal(new[] { Financeiro }, Cia.LerEstado(Estado)!.Favoritos);

            await financeiro.IniciarCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(financeiro.Parado);
            Assert.False(vm.MostrarParado);
            Assert.True(vm.HaTerminalRodando);

            // o aberto ganha uma aba, à frente e na cor do projeto; a árvore não muda
            Assert.Equal(new[] { financeiro }, vm.Abertos);
            Assert.True(financeiro.AVista);
            Assert.Equal(GroupPalette.DoNome("Financeiro"), financeiro.CorHex);
            Assert.Equal(new[] { "Favoritos", "Recentes", "DBISAM", "Private" }, Titulos(vm));
            Assert.Single(janela.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("aba"));
            Assert.Single(janela.GetVisualDescendants().OfType<TerminalControl>());

            // a primeira aba não muda a altura da faixa: a pesquisa fica onde estava. A barra
            // embaixo das abas tem a altura da faixa da pesquisa, e os botões dela são as mesmas pílulas
            Dispatcher.UIThread.RunJobs();
            var barra = janela.FindControl<Border>("BarraDaAba")!;
            var filtro = janela.FindControl<Grid>("LinhaDaPesquisa")!;
            Assert.Equal(Topo(barra), Topo(filtro));
            Assert.Equal(filtro.Bounds.Height, barra.Bounds.Height);
            Assert.All(barra.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible),
                b => Assert.Contains("pilula", b.Classes));
            Assert.All(Pilulas().Where(b => b.Parent != filtro), b => Assert.Equal(24, b.Bounds.Height));

            // o Claude sobe direto, sem shell, com o que o cia escolheria (sem sessão: a skill),
            // e o projeto vai para a frente dos recentes do cia
            var sessao = Assert.Single(vm.Sessoes);
            Assert.True(await Esperar(() => Tela(sessao).Contains("/delphi-writer")), Tela(sessao));
            Assert.DoesNotContain("echo", Tela(sessao)); // nada foi digitado num shell
            Assert.Equal(new Recente(Financeiro, null, "", "writer"),
                Cia.LerEstado(Estado)!.Recentes[0] with { Quando = null });
            Assert.True(await Esperar(() => Nomes(vm, MainViewModel.GrupoRecentes).FirstOrDefault() == "Financeiro"),
                "o recente gravado não chegou à árvore");
            Foto(janela, "janela.png");

            // o filtro vira a lista dos que batem, com a base de cada um; Enter vai ao primeiro
            vm.Filtro = "gt";
            Assert.Equal(new[] { "Resultados" }, Titulos(vm));
            Assert.Equal("Private", vm.Linhas.OfType<LinhaDoProjeto>().Single().Extra);
            vm.EscolherPrimeiro();
            Assert.Equal("GTerm", vm.Selecionado?.Nome);
            Assert.True(vm.MostrarParado);
            Assert.False(vm.Sessoes[0].Ativa);
            Assert.False(financeiro.AVista); // a aba fica, sem estar à frente
            var gterm = vm.Selecionado!;
            Assert.True(await Esperar(() => gterm.SessaoLida));
            Assert.Contains("/retomar", gterm.TextoDaSessao);
            Dispatcher.UIThread.RunJobs();
            Foto(janela, "filtro.png");

            // sem filtro, o GTerm fica na base recolhida: sem linha marcada, mas à vista
            vm.Filtro = "";
            Assert.Null(vm.LinhaSelecionada);
            Assert.Equal("GTerm", vm.Selecionado?.Nome);
            Assert.Equal(PastaDoGTerm, WorkspaceStore.Load().UltimaPasta);

            // Ctrl+Tab passa pelos abertos; Ctrl+1 é o primeiro favorito, Ctrl+9 não existe
            vm.SelecionarVizinho(1);
            Assert.Same(financeiro, vm.Selecionado);
            Assert.True(vm.Sessoes[0].Ativa);
            vm.SelecionarPorNumero(9);
            Assert.Same(financeiro, vm.Selecionado);

            // aberto não lê o quadro, mas escolher relê o tipo: o Claude aberto na pasta é quem
            // cria o projeto nela
            var dprDoFinanceiro = Path.Combine(Financeiro, "Financeiro.dpr");
            File.Delete(dprDoFinanceiro);
            vm.Selecionado = gterm;
            vm.Selecionado = financeiro;
            Assert.Equal(Cia.Icone("pasta").Glifo, financeiro.Icone);
            File.WriteAllText(dprDoFinanceiro, "");
            vm.Selecionado = gterm;
            vm.Selecionado = financeiro;
            Assert.Equal(Cia.Icone("delphi").Glifo, financeiro.Icone);
            Assert.Equal("Delphi", financeiro.Tipo);

            // o quadro do cia num projeto com CLAUDE.md, aberto pelo cia há pouco, num pedido.
            // O git e a sessão vêm postos à mão: a sessão estaria na conta do Claude de verdade
            var notas = Projeto(vm, "Notas");
            vm.Selecionado = notas;
            Assert.True(await Esperar(() => notas.GitLido && notas.SessaoLida));
            Assert.True(notas.TemClaudeMd);
            // o relógio fica parado: "ontem" e "de hoje" não mudam se o teste cruzar a meia-noite
            var agora = DateTime.Now;
            vm.Relogio = () => agora;
            notas.Git = new InfoDoGit(true, false, "develop", 3, 1, 0, agora.AddDays(-1), "Merge pull request #1 from bmsoft");
            notas.UltimaSessao = new UltimaSessao("abc", agora.AddDays(-1), 748, "Contagem de MensagemInicial.ini por grupo");
            Dispatcher.UIThread.RunJobs();
            quadro = Quadro(janela);
            foreach (var texto in new[]
                     {
                         "develop", "↑1", "3 arquivos alterados", "último commit ontem", "Merge pull request #1 from bmsoft",
                         "sim", "sessão ontem", "748 KB", "Contagem de MensagemInicial.ini por grupo",
                         " · pedido 6529 (writer)",
                     })
                Assert.Contains(texto, quadro);
            Assert.Contains(quadro, t => t?.StartsWith("aberto há 2") == true); // os 20 min do Montar, e o que o teste levou
            Assert.DoesNotContain("limpo", quadro);
            Assert.DoesNotContain("sem git", quadro);
            // a sessão de ontem, sem o contexto medido, não é retomada: o botão abre uma nova, o
            // texto diz por quê, e o Continuar aparece
            Assert.Equal("Abrir o Claude", notas.RotuloDeAbrir);
            Assert.Equal("A última sessão não é de hoje e não teve o contexto medido: abre uma sessão nova " +
                         "na /delphi-writer. Ela fica guardada.", notas.TextoDaSessao);
            Assert.True(notas.PodeContinuar);

            // o menu da linha acompanha o quadro: o Continuar só com uma sessão que o Abrir não retoma
            var linhaDeNotas = new LinhaDoProjeto(vm, notas, MainViewModel.GrupoRecentes);
            MenuItem Continuar() => janela.MenuDe(linhaDeNotas).Items.OfType<MenuItem>()
                .Single(m => m.Header as string == "Continuar a última sessão");
            Assert.True(Continuar().IsVisible);

            // a de hoje, pequena, é: nada a avisar, e o contexto no lugar do tamanho
            notas.UltimaSessao = notas.UltimaSessao! with { Quando = agora, Contexto = 40_000 };
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("40 mil tokens", Quadro(janela));
            Assert.Equal("Retomar a sessão", notas.RotuloDeAbrir);
            Assert.Equal("", notas.TextoDaSessao);
            Assert.False(notas.TemTextoDaSessao);
            Assert.False(notas.PodeContinuar);
            // o item some, e volta sozinho se a sessão chegar com o menu já montado
            var noMenu = Continuar();
            Assert.False(noMenu.IsVisible);

            // o app ficou aberto e o dia virou: relida, a sessão é a mesma, mas não é mais de hoje.
            // O botão, o texto e o Continuar mudam sem ninguém trocar a sessão
            var hoje = agora;
            agora = hoje.AddDays(1);
            var avisados = new List<string?>();
            notas.PropertyChanged += (_, e) => avisados.Add(e.PropertyName);
            notas.MostrarSessao(notas.UltimaSessao);
            Assert.Contains(nameof(ProjetoViewModel.RotuloDeAbrir), avisados);
            Assert.Contains(nameof(ProjetoViewModel.PodeContinuar), avisados);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Abrir o Claude", notas.RotuloDeAbrir);
            Assert.StartsWith("A última sessão não é de hoje:", notas.TextoDaSessao);
            Assert.Contains("sessão ontem", Quadro(janela));
            Assert.True(noMenu.IsVisible);
            agora = hoje;
            notas.MostrarSessao(notas.UltimaSessao);
            Assert.Equal("Retomar a sessão", notas.RotuloDeAbrir);

            // grande, de hoje: o motivo é o tamanho
            notas.UltimaSessao = notas.UltimaSessao! with { Contexto = 480_000 };
            Assert.Equal("A última sessão tem 480 mil tokens de contexto: abre uma sessão nova na /delphi-writer. " +
                         "Ela fica guardada.", notas.TextoDaSessao);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("Continuar a última", janela.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
            Foto(janela, "quadro.png");
        }
        finally
        {
            vm.EncerrarTudo(); // sem terminal rodando a janela fecha sem perguntar
            janela.Close();
        }
    }

    /// <summary>
    /// O modo Sessões é o cl com tela: as conversas de todas as pastas, as favoritas em cima e
    /// as outras por dia. A pesquisa filtra pelo título e pelo projeto; escolher mostra o
    /// quadro da conversa no lugar do terminal; retomar abre a aba do projeto com o --resume
    /// dela, também de pasta fora das bases; e há o Claude sem conversa nenhuma.
    /// </summary>
    [AvaloniaFact]
    public async Task SessoesSaoOClComTela()
    {
        Montar();
        Directory.CreateDirectory(Solto);
        var boleto = ContaDeTeste.Conversa(ContaDoClaude, Notas, "Boleto do Sicoob", DateTime.Now.AddMinutes(-30));
        var quadro = ContaDeTeste.Conversa(ContaDoClaude, PastaDoGTerm, "Quadro do cia", DateTime.Now.AddDays(-1));
        var script = ContaDeTeste.Conversa(ContaDoClaude, Solto, "Script solto", DateTime.Now.AddDays(-3));
        File.WriteAllText(EstadoDoCl, $$"""{ "favoritas": [ "{{quadro}}" ] }""");

        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            vm.VerSessoesCommand.Execute(null);
            Assert.True(await Esperar(() => vm.SessoesLidas));
            Dispatcher.UIThread.RunJobs();

            LinhaDaSessao Linha(string id) => vm.Linhas.OfType<LinhaDaSessao>().Single(l => l.Sessao.Id == id);
            Assert.Equal(new[] { "Favoritas", "Hoje", "Esta semana" }, Titulos(vm));
            Assert.Equal(new[] { quadro, boleto, script }, vm.Linhas.OfType<LinhaDaSessao>().Select(l => l.Sessao.Id));
            Assert.StartsWith("Notas · há 3", Linha(boleto).Detalhe);
            Assert.Equal("GTerm", Linha(quadro).Projeto);
            Assert.Equal("Solto", Linha(script).Projeto);
            Assert.Equal("Sessões", vm.MarcaDoFiltro);
            Assert.Equal(3, janela.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("sessao")));

            // entrar nas Sessões mostra a primeira favorita, marcada na árvore
            Assert.Same(Linha(quadro), vm.SessaoAVista);
            Assert.Same(Linha(quadro), vm.LinhaSelecionada);
            Assert.True(vm.MostrarSessao);

            // a estrela cheia fica à vista na favorita
            var estrela = janela.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Classes.Contains("estrela") && b.DataContext is LinhaDaSessao l && l.Sessao.Id == quadro);
            Assert.Contains("favorito", estrela.Classes);
            Assert.Equal(1, estrela.Opacity);

            // a pesquisa olha o título e o projeto
            vm.Filtro = "solto";
            Assert.Equal(new[] { script }, vm.Linhas.OfType<LinhaDaSessao>().Select(l => l.Sessao.Id));
            vm.Filtro = "gterm";
            Assert.Equal(new[] { quadro }, vm.Linhas.OfType<LinhaDaSessao>().Select(l => l.Sessao.Id));
            vm.Filtro = "";

            // escolher a conversa mostra o quadro dela no lugar do projeto parado
            vm.LinhaSelecionada = Linha(boleto);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(Linha(boleto), vm.SessaoAVista);
            Assert.True(vm.MostrarSessao);
            Assert.False(vm.MostrarParado);
            Assert.Null(vm.Aviso);
            var textos = Quadro(janela);
            Assert.Contains("develop", textos);
            Assert.Contains(textos, t => t?.StartsWith("há 3") == true);
            Assert.Contains(boleto, textos);
            Foto(janela, "sessoes.png");

            // favoritar entra na frente das favoritas do cl, e o Hoje fica vazio
            Linha(boleto).FavoritarCommand.Execute(null);
            Assert.Equal(new[] { boleto, quadro }, SessoesDoClaude.LerFavoritas(EstadoDoCl));
            Assert.Equal(new[] { "Favoritas", "Esta semana" }, Titulos(vm));
            Assert.Same(Linha(boleto), vm.LinhaSelecionada);

            // retomar abre a aba do projeto com o --resume da conversa, e o terminal aparece
            await Linha(boleto).RetomarCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            var notas = Projeto(vm, "Notas");
            Assert.Same(notas, vm.Selecionado);
            Assert.False(vm.MostrarSessao);
            Assert.True(notas.AVista);
            Assert.True(await Esperar(() => Tela(notas.Sessao!).Contains("--resume " + boleto)), Tela(notas.Sessao!));
            Assert.Equal("retomada", Cia.LerEstado(Estado)!.Recentes[0].Modo);

            // fora das bases a pasta vira um projeto avulso, com aba e sem linha na árvore
            await Linha(script).RetomarCommand.ExecuteAsync(null);
            var solto = vm.Abertos.Last();
            Assert.Equal("Solto", solto.Nome);
            Assert.True(await Esperar(() => Tela(solto.Sessao!).Contains("--resume " + script)), Tela(solto.Sessao!));

            // o Claude sem conversa: limpo, na pasta pessoal, numa aba Claude
            await vm.NovaConversaCommand.ExecuteAsync(null);
            var claude = vm.Abertos.Last();
            Assert.Equal("Claude", claude.Nome);
            Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), claude.Pasta);
            Assert.Same(claude, vm.Selecionado);
            Assert.Equal(new[] { "Notas", "Solto", "Claude" }, vm.Abertos.Select(p => p.Nome));

            // de volta aos projetos, a árvore do cia
            vm.VerProjetosCommand.Execute(null);
            Assert.Equal(new[] { "Favoritos", "Recentes", "DBISAM", "Private" }, Titulos(vm));
            Assert.Equal("Projetos", vm.MarcaDoFiltro);
            Assert.Same(claude, vm.Selecionado);
            Assert.False(vm.MostrarSessao);

            // e nas Sessões de novo, sem esperar a leitura: a primeira favorita, a mais nova
            // delas, e não a última conversa escolhida
            vm.VerSessoesCommand.Execute(null);
            Assert.Same(Linha(boleto), vm.SessaoAVista);
            Assert.Same(Linha(boleto), vm.LinhaSelecionada);
            vm.LinhaSelecionada = Linha(script);
            vm.VerProjetosCommand.Execute(null);
            vm.VerSessoesCommand.Execute(null);
            Assert.Same(Linha(boleto), vm.SessaoAVista);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>Os favoritos são todos numerados, como o [n] do cia, também depois do nono.</summary>
    [AvaloniaFact]
    public void FavoritosNumeradosDepoisDoNono()
    {
        Montar();
        for (var i = 1; i <= 10; i++) Directory.CreateDirectory(Path.Combine(Particular, "Extra" + i));
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            foreach (var p in vm.Projetos.Where(p => p.Nome.StartsWith("Extra")).ToList()) p.FavoritarCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Enumerable.Range(1, 11).Select(n => n.ToString()),
                vm.Linhas.OfType<LinhaDoProjeto>().Where(l => l.NosFavoritos).Select(l => l.Extra));
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// A ordem dos favoritos (a do Ctrl+número e do [n] do cia) muda arrastando a linha: ela
    /// acompanha o mouse, e a ordem nova só é gravada ao soltar. Clique sem arrastar só
    /// escolhe, e Alt+setas faz o mesmo que o arrastar pelo teclado.
    /// </summary>
    [AvaloniaFact]
    public void FavoritosMudamDeOrdemArrastando()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Projeto(vm, "Notas").FavoritarCommand.Execute(null);
            Projeto(vm, "GTerm").FavoritarCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "Financeiro", "Notas", "GTerm" }, Nomes(vm, MainViewModel.GrupoFavoritos));

            // em cima do nome: a estrela e o ▶ ficam na ponta direita da linha
            Point Linha(string nome)
            {
                var item = janela.GetVisualDescendants().OfType<ListBoxItem>().Single(i =>
                    i.IsVisible && i.DataContext is LinhaDoProjeto { NosFavoritos: true } l && l.Projeto.Nome == nome);
                return item.TranslatePoint(new Point(60, item.Bounds.Height / 2), janela)!.Value;
            }

            var gterm = Linha("GTerm");
            janela.MouseDown(gterm, MouseButton.Left);
            janela.MouseMove(new Point(gterm.X, gterm.Y - 8), RawInputModifiers.LeftMouseButton);
            Assert.Equal(new[] { "Financeiro", "Notas", "GTerm" }, Nomes(vm, MainViewModel.GrupoFavoritos));
            janela.MouseMove(Linha("Financeiro"), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "GTerm", "Financeiro", "Notas" }, Nomes(vm, MainViewModel.GrupoFavoritos));
            Assert.Equal(new[] { Financeiro, Notas, PastaDoGTerm }, Cia.LerEstado(Estado)!.Favoritos); // ainda não soltou

            janela.MouseUp(Linha("GTerm"), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { PastaDoGTerm, Financeiro, Notas }, Cia.LerEstado(Estado)!.Favoritos);
            Assert.Equal(new[] { "1", "2", "3" },
                vm.Linhas.OfType<LinhaDoProjeto>().Where(l => l.NosFavoritos).Select(l => l.Extra));
            vm.SelecionarPorNumero(1);
            Assert.Equal("GTerm", vm.Selecionado?.Nome);

            var notas = Linha("Notas");
            janela.MouseDown(notas, MouseButton.Left);
            janela.MouseUp(notas, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Notas", vm.Selecionado?.Nome);
            Assert.Equal(new[] { PastaDoGTerm, Financeiro, Notas }, Cia.LerEstado(Estado)!.Favoritos);

            janela.FindControl<ListBox>("Lista")!.Focus();
            janela.KeyPress(Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { PastaDoGTerm, Notas, Financeiro }, Cia.LerEstado(Estado)!.Favoritos);
            Assert.Equal("Notas", vm.Selecionado?.Nome);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// A pasta sem tipo com projetos dentro (nota do GNotas, 15/12/2026: Tools, Testes64, Todos
    /// os Projetos BM) abre na árvore como no Explorer: pela seta, por → e ←. O que está dentro
    /// é projeto da base: abre como o cia abriria pelo caminho, vira favorito e a pesquisa acha.
    /// A árvore lembra as pastas abertas, e o favorito de dentro continua com a pasta fechada e
    /// com o app aberto de novo.
    /// </summary>
    [AvaloniaFact]
    public async Task PastaComProjetosDentroAbreNaArvore()
    {
        Montar();
        var tools = Path.Combine(Bmsoft, "Tools");
        var fixRec = Path.Combine(tools, "FixRec");
        Directory.CreateDirectory(Path.Combine(fixRec, "Win32"));
        File.WriteAllText(Path.Combine(fixRec, "FixRec.dpr"), "");
        Directory.CreateDirectory(Path.Combine(tools, "Velhos", "Bina"));

        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        var base_ = "base:" + Bmsoft;
        LinhaDoProjeto Linha(string nome) =>
            vm.Linhas.OfType<LinhaDoProjeto>().Single(l => l.Grupo == base_ && l.Projeto.Nome == nome);
        Button Seta(string nome) => janela.GetVisualDescendants().OfType<Button>()
            .Single(b => b.Classes.Contains("seta") && b.DataContext == Linha(nome));
        TextBlock Icone(string nome) => janela.GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Classes.Contains("nerd") && t.DataContext == Linha(nome));
        double X(Visual v) => v.TranslatePoint(default, janela)!.Value.X;
        void Clicar(Button b)
        {
            Dispatcher.UIThread.RunJobs(); // a linha pode ter descido com a árvore remontada
            var meio = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), janela)!.Value;
            janela.MouseDown(meio, MouseButton.Left);
            janela.MouseUp(meio, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        try
        {
            janela.Show();
            Titulo(vm, "DBISAM").AlternarCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            // fechada, a base mostra só o primeiro nível, como o cia; a seta só na pasta sem tipo,
            // no recuo, e os ícones do mesmo nível continuam alinhados
            Assert.Equal(new[] { "Financeiro", "Notas", "Tools" }, Nomes(vm, base_));
            Assert.Equal(3, Titulo(vm, "DBISAM").Contagem);
            Assert.True(Linha("Tools").TemSeta);
            Assert.False(Linha("Financeiro").TemSeta);
            Assert.True(Seta("Tools").IsEffectivelyVisible);
            Assert.False(Seta("Financeiro").IsVisible);
            Assert.Equal(X(Icone("Financeiro")), X(Icone("Tools")));
            Assert.True(X(Seta("Tools")) + Seta("Tools").Bounds.Width <= X(Icone("Tools")));
            Assert.True(X(Seta("Tools")) > X(janela.FindControl<ListBox>("Lista")!));

            // a seta abre: o que está dentro vem embaixo, um nível adiante. O FixRec (Delphi, com
            // o Win32 dentro) não abre; a pasta Velhos abre
            Clicar(Seta("Tools"));
            Assert.Equal(new[] { "Financeiro", "Notas", "Tools", "FixRec", "Velhos" }, Nomes(vm, base_));
            Assert.Equal(3, Titulo(vm, "DBISAM").Contagem);
            Assert.True(Linha("Tools").Aberta);
            Assert.Equal(1, Linha("FixRec").Nivel);
            Assert.False(Linha("FixRec").TemSeta);
            Assert.True(Linha("Velhos").TemSeta);
            Assert.Equal(new[] { tools }, WorkspaceStore.Load().PastasAbertas);
            Assert.Equal("Financeiro", vm.Selecionado?.Nome); // a seta não escolhe a linha
            Assert.Equal(X(Icone("Tools")) + 14, X(Icone("FixRec")));
            Foto(janela, "pastas.png");

            // → abre e ← fecha a pasta da linha escolhida
            var velhos = janela.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext == Linha("Velhos"));
            var nome = velhos.TranslatePoint(new Point(velhos.Bounds.Width / 2, velhos.Bounds.Height / 2), janela)!.Value;
            janela.MouseDown(nome, MouseButton.Left);
            janela.MouseUp(nome, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Velhos", vm.Selecionado?.Nome);
            janela.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "Financeiro", "Notas", "Tools", "FixRec", "Velhos", "Bina" }, Nomes(vm, base_));
            Assert.Equal(2, Linha("Bina").Nivel);
            Assert.Same(Linha("Velhos"), vm.LinhaSelecionada);
            janela.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "Financeiro", "Notas", "Tools", "FixRec", "Velhos" }, Nomes(vm, base_));

            // o de dentro é projeto da base: na DBISAM o Claude abre na /delphi-writer, como o cia
            // decide pelo caminho, e ele vira favorito
            var projeto = Projeto(vm, "FixRec");
            Assert.True(projeto.EhDaBmsoft);
            projeto.FavoritarCommand.Execute(null);
            Assert.Equal(new[] { "Financeiro", "FixRec" }, Nomes(vm, MainViewModel.GrupoFavoritos));
            Assert.Equal(new[] { Financeiro, fixRec }, Cia.LerEstado(Estado)!.Favoritos);

            // a pasta fechada e o app aberto de novo: o favorito continua, com o número dele, e a
            // pesquisa acha, com a pasta de cima ao lado
            PointerEventArgs? apertou = null;
            Seta("Tools").AddHandler(InputElement.PointerPressedEvent, (_, e) => apertou = e, RoutingStrategies.Tunnel, handledEventsToo: true);
            Clicar(Seta("Tools"));
            Assert.Equal(new[] { "Financeiro", "Notas", "Tools" }, Nomes(vm, base_));
            Assert.Equal(new[] { "Financeiro", "FixRec" }, Nomes(vm, MainViewModel.GrupoFavoritos));
            var outra = new MainViewModel(new Dialogos());
            Assert.Equal(new[] { "Financeiro", "FixRec" }, Nomes(outra, MainViewModel.GrupoFavoritos));
            Assert.Equal("2", outra.Linhas.OfType<LinhaDoProjeto>().Single(l => l.Projeto.Nome == "FixRec").Extra);
            // da pasta fechada não se lê nada: ficam só as lembradas, o favorito e a última à vista
            Assert.Equal(new[] { "Financeiro", "FixRec", "GTerm", "Notas", "Tools", "Velhos" }, outra.Projetos.Select(p => p.Nome).Order());
            Assert.Equal("Velhos", outra.Selecionado?.Nome);
            outra.Filtro = "fix";
            Assert.Equal(new[] { "FixRec" }, Nomes(outra, MainViewModel.GrupoResultados));
            Assert.Equal("Tools", outra.Linhas.OfType<LinhaDoProjeto>().Single().Extra);

            // o duplo clique na seta, de quem vem do Explorer, não sobe o Claude na pasta: o Avalonia
            // não repassa o segundo clique ao botão, e a lista o recebe como o duplo clique da linha
            var pasta = Projeto(vm, "Tools");
            Seta("Tools").RaiseEvent(new TappedEventArgs(Gestures.DoubleTappedEvent, apertou!));
            Assert.Null(pasta.IniciarCommand.ExecutionTask);
            janela.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Tools" && t.DataContext == Linha("Tools"))
                .RaiseEvent(new TappedEventArgs(Gestures.DoubleTappedEvent, apertou!));
            Assert.True(await Esperar(() => pasta.Sessao is not null)); // no nome, sobe

            // num grupo do usuário, o de dentro sai da pasta de cima
            Linha("Tools").AlternarPastaCommand.Execute(null);
            var fiscal = vm.CriarGrupo("Fiscal");
            vm.MoverProjeto(projeto, fiscal);
            Assert.Equal(new[] { "FixRec" }, Nomes(vm, fiscal));
            Assert.Equal(new[] { "Financeiro", "Notas", "Tools", "Velhos" }, Nomes(vm, base_));
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// O segundo terminal embaixo ou ao lado do principal, com o divisor entre os dois para
    /// arrastar (nota do GNotas, 15/12/2026). A parte de cada um e o lado ficam gravados, e sem o
    /// segundo terminal o principal volta a ter a área inteira.
    /// </summary>
    [AvaloniaFact]
    public async Task SegundoTerminalEmbaixoOuAoLadoComDivisor()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        var principal = janela.FindControl<Border>("Cartao")!;
        var segundo = janela.FindControl<Border>("CartaoDoAuxiliar")!;
        var divisor = janela.FindControl<GridSplitter>("DivisorDoAuxiliar")!;
        Rect Onde(Visual v) => new(v.TranslatePoint(default, janela)!.Value, v.Bounds.Size);
        try
        {
            janela.Show();
            var financeiro = Projeto(vm, "Financeiro");
            await financeiro.IniciarCommand.ExecuteAsync(null);
            await vm.AlternarAuxiliarCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            // embaixo, como sempre foi, com 30% da altura e o divisor no vão de 8 entre os cartões
            var (p, s, d) = (Onde(principal), Onde(segundo), Onde(divisor));
            Assert.False(vm.AuxiliarAoLado);
            Assert.Equal(p.X, s.X);
            Assert.Equal(p.Width, s.Width);
            Assert.Equal(p.Bottom, d.Y);
            Assert.Equal(8, d.Height);
            Assert.Equal(d.Bottom, s.Y);
            Assert.Equal(0.3, s.Height / (p.Height + s.Height), 2);

            // o divisor arrastado 80 para cima: o segundo cresce, e a parte dele fica gravada
            var meio = d.Center;
            janela.MouseDown(meio, MouseButton.Left);
            janela.MouseMove(meio - new Point(0, 40), RawInputModifiers.LeftMouseButton);
            janela.MouseMove(meio - new Point(0, 80), RawInputModifiers.LeftMouseButton);
            janela.MouseUp(meio - new Point(0, 80), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            (p, s) = (Onde(principal), Onde(segundo));
            Assert.Equal(d.Height, Onde(divisor).Height);
            Assert.True(s.Height > 0.3 * (p.Height + s.Height) + 60, $"o segundo ficou com {s.Height} de {p.Height + s.Height}");
            Assert.Equal(s.Height / (p.Height + s.Height), WorkspaceStore.Load().ParteDoAuxiliar, 2);
            var parte = vm.ParteDoAuxiliar;

            // ao lado: a mesma parte, na largura, e o botão passa a oferecer o embaixo
            var virar = janela.FindControl<Button>("VirarAuxiliar")!;
            Assert.Equal(Glifos.AoLado, virar.GetVisualDescendants().OfType<TextBlock>().Single().Text);
            virar.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            (p, s, d) = (Onde(principal), Onde(segundo), Onde(divisor));
            Assert.True(WorkspaceStore.Load().AuxiliarAoLado);
            Assert.Equal(Glifos.Embaixo, virar.GetVisualDescendants().OfType<TextBlock>().Single().Text);
            Assert.Equal(p.Y, s.Y);
            Assert.Equal(p.Height, s.Height);
            Assert.Equal(p.Right, d.X);
            Assert.Equal(8, d.Width);
            Assert.Equal(d.Right, s.X);
            Assert.Equal(parte, s.Width / (p.Width + s.Width), 2);
            Foto(janela, "auxiliar-ao-lado.png");

            // o projeto sem segundo terminal: o principal fica com a área inteira
            var area = Onde(janela.FindControl<Grid>("AreaDosTerminais")!);
            vm.Ver(Projeto(vm, "Notas"));
            Dispatcher.UIThread.RunJobs();
            Assert.False(segundo.IsVisible);
            Assert.Equal(area, Onde(principal));
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>O motivo de o app existir: nada se encerra sem confirmação.</summary>
    [AvaloniaFact]
    public async Task EncerrarSoComConfirmacao()
    {
        Montar();
        var dialogos = new Dialogos();
        var vm = new MainViewModel(dialogos);
        try
        {
            var p = vm.Selecionado!;
            await p.IniciarCommand.ExecuteAsync(null);

            dialogos.Resposta = false;
            await p.EncerrarCommand.ExecuteAsync(null);
            Assert.Equal(1, dialogos.Perguntas);
            Assert.True(p.Vivo);

            dialogos.Resposta = true;
            await p.EncerrarCommand.ExecuteAsync(null);
            Assert.False(p.Vivo);
            Assert.Empty(vm.Sessoes);
            Assert.True(vm.MostrarParado);
            Assert.Empty(vm.Abertos); // a aba vai junto
            Assert.False(vm.HaTerminalRodando);
        }
        finally
        {
            vm.EncerrarTudo();
        }
    }

    /// <summary>
    /// A marca do prompt atravessa o pseudoconsole de verdade: sem isso o ponto da árvore
    /// nunca sairia do amarelo.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("cmd", '>')]
    [InlineData("gitbash", '$')]
    public async Task ComandoNoShellDeVerdadeTerminaVerde(string shell, char prompt)
    {
        Directory.CreateDirectory(_raiz);
        using var sessao = new TerminalSessao(new Projeto { Pasta = _raiz, Shell = shell });
        try
        {
            sessao.Iniciar();
        }
        catch (FileNotFoundException)
        {
            return; // sem Git instalado não há o que testar
        }

        Assert.True(await Esperar(() => Tela(sessao).Contains(prompt)), "sem prompt");
        Assert.Equal(EstadoDoTerminal.Ocioso, sessao.Estado);

        sessao.Modelo.Send("echo oi\r");
        Assert.Equal(EstadoDoTerminal.Rodando, sessao.Estado);
        Assert.True(await Esperar(() => sessao.Estado == EstadoDoTerminal.Concluido), "ficou em " + sessao.Estado);
    }

    /// <summary>
    /// O comando de abertura é digitado quando o shell mostra o prompt, e o aviso de um
    /// hook chega à sessão pelo arquivo que ela mesma entregou ao shell na variável.
    /// </summary>
    [AvaloniaFact]
    public async Task ComandoDeAberturaRodaEOAvisoDoHookChega()
    {
        var projeto = new Projeto { Pasta = _raiz, Shell = "cmd", Comando = "echo aberto-%GTERM_ESTADO:~-7%" };
        using var sessao = new TerminalSessao(projeto);
        sessao.Iniciar();

        // a saída do echo prova as duas coisas: o comando rodou e a variável existe no shell
        Assert.True(await Esperar(() => Tela(sessao).Contains("\naberto-.estado")), Tela(sessao));
        Assert.True(await Esperar(() => sessao.Estado == EstadoDoTerminal.Concluido), "ficou em " + sessao.Estado);

        // o que o hook faria: o próprio shell grava o aviso no arquivo dele. O pause segura o
        // prompt, como o Claude ainda aberto: o prompt de volta diz que ele saiu (Atividade.FecharOsc),
        // e um tique que lesse o aviso antes de a marca do prompt chegar à tela ficava em Concluido
        sessao.Modelo.Send("echo aguardando 1> \"%GTERM_ESTADO%\" & pause\r");
        Assert.True(await Esperar(() => sessao.Estado == EstadoDoTerminal.Aguardando), "ficou em " + sessao.Estado);
    }

    /// <summary>
    /// Sair pelo comando do próprio programa, como o /exit do Claude: o Ctrl+C antes larga o
    /// que estava digitado, e o comando chega inteiro, com o Enter. Aqui, o exit do cmd.
    /// </summary>
    [AvaloniaFact]
    public async Task SairDigitaOComandoDeSaida()
    {
        using var sessao = new TerminalSessao(new Projeto { Pasta = _raiz, Shell = "cmd" });
        sessao.Iniciar();
        Assert.True(await Esperar(() => Tela(sessao).Contains('>')), "sem prompt");

        sessao.Modelo.Send("echo meio digitado");
        Assert.True(await Esperar(() => Tela(sessao).Contains("meio digitado")), Tela(sessao));
        Assert.True(await sessao.SairAsync("exit", TimeSpan.FromSeconds(10)), Tela(sessao));
        Assert.True(sessao.Encerrada);
        Assert.DoesNotContain("digitadoexit", Tela(sessao));
        Assert.True(await sessao.SairAsync("exit", TimeSpan.FromSeconds(10))); // já saiu: nada a fazer
    }

    /// <summary>
    /// O Claude que imprime o "Resume this session with" e não sai: passado o prazo depois do aviso
    /// de fim (o hook SessionEnd), o processo é encerrado, e o terminal fica com o aviso e o Enter.
    /// Um aviso mais novo dentro do prazo segura, e o processo que não é o Claude (um shell) fica.
    /// </summary>
    [AvaloniaFact]
    public async Task ClaudeQueNaoSaiDepoisDoFimDaSessaoEEncerrado()
    {
        // o cmd no lugar do Claude: continua aberto depois do aviso de fim, como o Claude preso
        using var claude = new TerminalSessao(() => Arranque.DoClaude(new Projeto { Pasta = _raiz }, "cmd.exe", "/k"))
            { PrazoDepoisDoFim = TimeSpan.FromSeconds(2) };
        using var shell = new TerminalSessao(() => new Arranque("cmd.exe /k", _raiz, null, null))
            { PrazoDepoisDoFim = TimeSpan.FromMilliseconds(200) };
        claude.Iniciar();
        shell.Iniciar();

        async Task Avisar(TerminalSessao s, string aviso, bool esperaComando)
        {
            s.Modelo.Send($"echo {aviso}> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => s.EsperaComando == esperaComando), aviso + " não chegou: " + Tela(s));
        }

        // segue vivo por todo o tempo, e não só no fim dele
        async Task<bool> Vivo(TerminalSessao s, TimeSpan tempo)
        {
            var relogio = Stopwatch.StartNew();
            while (relogio.Elapsed < tempo && !s.Encerrada)
            {
                await Task.Delay(100);
                Dispatcher.UIThread.RunJobs();
            }
            return !s.Encerrada;
        }

        foreach (var s in new[] { claude, shell })
        {
            Assert.True(await Esperar(() => Tela(s).Contains('>')), "sem prompt: " + Tela(s));
            await Avisar(s, "pronto a", true);
        }

        // o fim e outro aviso logo depois: a sessão continuou, e o processo fica
        await Avisar(claude, "fim b", false);
        await Avisar(claude, "pronto c", true);
        Assert.True(await Vivo(claude, TimeSpan.FromSeconds(3)), Tela(claude));

        // o shell não é o Claude: o fim de um claude aberto nele não encerra nada
        await Avisar(shell, "fim d", false);
        Assert.True(await Vivo(shell, TimeSpan.FromSeconds(1)), Tela(shell));

        // só o fim: o processo é encerrado, e o terminal fica como numa saída normal
        claude.PrazoDepoisDoFim = TimeSpan.FromMilliseconds(200);
        await Avisar(claude, "fim e", false);
        Assert.True(await Esperar(() => claude.Encerrada), "o processo não foi encerrado: " + Tela(claude));
        Assert.Contains("Claude encerrado — Enter retoma a sessão", Tela(claude));

        // o Enter sobe outro, e o fim que ficou no arquivo não o encerra
        claude.Modelo.Send("\r");
        Assert.True(await Esperar(() => !claude.Encerrada), Tela(claude));
        Assert.True(await Vivo(claude, TimeSpan.FromSeconds(1)), Tela(claude));
    }

    /// <summary>
    /// Os outros jeitos de abrir o Claude: com um já aberto, só depois de confirmar, e num
    /// processo novo. Ao sair do Claude, o Enter retoma a sessão em vez de repetir o modo.
    /// </summary>
    [AvaloniaFact]
    public async Task OutrosJeitosDeAbrirSoInterrompemComConfirmacao()
    {
        Montar();
        var dialogos = new Dialogos();
        var vm = new MainViewModel(dialogos) { PrazoDaSaida = TimeSpan.FromSeconds(1) }; // o echo não sai pelo /exit
        try
        {
            var p = vm.Selecionado!;
            await p.IniciarCommand.ExecuteAsync(null);
            var antes = p.Sessao!;
            antes.Medir(160, 30); // sem janela não há tela para medir; os próximos herdam esta medida
            Assert.True(await Esperar(() => Tela(antes).Contains("/delphi-writer")), Tela(antes));
            Assert.Equal(0, dialogos.Perguntas); // abrir num projeto parado não pergunta nada

            dialogos.Resposta = false;
            await p.SessaoNovaCommand.ExecuteAsync(null);
            Assert.Same(antes, p.Sessao);
            Assert.Equal(1, dialogos.Perguntas);

            dialogos.Resposta = true;
            dialogos.Texto = "12a"; // pedido vai para a linha de comando: só número
            await p.PedidoCommand.ExecuteAsync(null);
            Assert.Same(antes, p.Sessao);
            Assert.Contains("inválido", vm.Aviso);

            // o de antes recebe o /exit; como o echo não sai por ele, é encerrado no fim do prazo
            dialogos.Texto = "4321";
            await p.PedidoCommand.ExecuteAsync(null);
            Assert.Contains("/exit", Tela(antes));
            var pedido = p.Sessao!;
            Assert.NotSame(antes, pedido);
            Assert.True(p.Vivo);
            Assert.Null(vm.Aviso);
            Assert.True(await Esperar(() => Tela(pedido).Contains("\"/pedido 4321\"")), Tela(pedido));
            Assert.Equal("4321", Cia.LerEstado(Estado)!.Recentes[0].Pedido);

            // o Claude saiu: o terminal avisa, e o Enter abre de novo retomando, sem o pedido
            pedido.Modelo.Send("exit\r");
            Assert.True(await Esperar(() => pedido.Encerrada), "o processo não terminou");
            Assert.False(p.Vivo);
            Assert.Contains("Claude encerrado — Enter retoma a sessão", Tela(pedido));
            pedido.Modelo.Send("\r");
            Assert.True(await Esperar(() => !pedido.Encerrada && Tela(pedido).Contains("/delphi-writer")), Tela(pedido));
            Assert.Same(pedido, p.Sessao);
            Assert.Equal("", Cia.LerEstado(Estado)!.Recentes[0].Pedido);
        }
        finally
        {
            vm.EncerrarTudo();
        }
    }

    /// <summary>
    /// O Enter depois de sair do Claude volta à sessão que estava no terminal, e só a ela. Aberto
    /// sem skill e fechado sem conversa, não retoma a última do projeto, que é de outro dia: abre
    /// como o cia. Depois de uma conversa, volta a ela, mesmo grande, e de novo se sair sem digitar.
    /// </summary>
    [AvaloniaFact]
    public async Task EnterSoRetomaASessaoQueEstavaNoTerminal()
    {
        Montar();
        var vm = new MainViewModel(new Dialogos());
        try
        {
            var p = Projeto(vm, "Notas");
            p.Projeto.Conta = ContaDoClaude; // as conversas do teste, não as do Claude de verdade
            var antiga = ContaDeTeste.Conversa(ContaDoClaude, Notas, "Remessa antiga", DateTime.Now.AddDays(-2));

            await p.SemSkillCommand.ExecuteAsync(null);
            var sessao = p.Sessao!;
            sessao.Medir(160, 50);
            Assert.True(await Esperar(() => p.Vivo));

            async Task SairEDarEnter()
            {
                sessao.Modelo.Send("exit\r");
                Assert.True(await Esperar(() => sessao.Encerrada), "o processo não terminou");
                sessao.Modelo.Send("\r");
            }

            await SairEDarEnter();
            Assert.True(await Esperar(() => !sessao.Encerrada && Tela(sessao).Contains("/delphi-writer")), Tela(sessao));
            Assert.DoesNotContain("--resume", Tela(sessao));

            // a conversa feita neste terminal, já com 300 mil tokens: o cia não a retomaria
            // sozinho, mas é a que estava ali
            var nova = ContaDeTeste.Conversa(ContaDoClaude, Notas, null, DateTime.Now, null,
                """{"isSidechain":false,"message":{"usage":{"input_tokens":5,"cache_creation_input_tokens":0,"cache_read_input_tokens":300000}},"type":"assistant"}""",
                """{"type":"ai-title","aiTitle":"Conversa de agora"}""");
            // cada subida limpa a tela: sem o aviso da saída, o que está nela é do Claude novo
            bool Retomou() => !sessao.Encerrada && !Tela(sessao).Contains("Claude encerrado") &&
                              Tela(sessao).Contains("--resume " + nova);

            await SairEDarEnter();
            Assert.True(await Esperar(Retomou), Tela(sessao));

            // saiu sem digitar nada: o arquivo não mudou depois da subida, e é ela de novo
            await SairEDarEnter();
            Assert.True(await Esperar(Retomou), Tela(sessao));
            Assert.DoesNotContain(antiga, Tela(sessao));
        }
        finally
        {
            vm.EncerrarTudo();
        }
    }

    /// <summary>
    /// Favoritar grava no estado do cia sem mexer no resto dele, e o que o cia grava de lá
    /// (ou uma pasta nova na base) aparece na árvore sem reabrir o app.
    /// </summary>
    [AvaloniaFact]
    public async Task FavoritosSaoOsDoCiaNosDoisSentidos()
    {
        Montar();
        var vm = new MainViewModel(new Dialogos());
        try
        {
            var notas = Projeto(vm, "Notas");
            notas.FavoritarCommand.Execute(null);
            Assert.True(notas.Favorito);
            Assert.Equal("Tirar dos favoritos", notas.RotuloDoFavorito);
            Assert.Equal(new[] { "Financeiro", "Notas" }, Nomes(vm, MainViewModel.GrupoFavoritos));

            // a ordem é a do Ctrl+número e do [n] do cia
            vm.Linhas.OfType<LinhaDoProjeto>().Single(l => l.Projeto == notas).SubirCommand.Execute(null);
            Assert.Equal(new[] { "Notas", "Financeiro" }, Nomes(vm, MainViewModel.GrupoFavoritos));
            vm.SelecionarPorNumero(1);
            Assert.Same(notas, vm.Selecionado);

            var gravado = Cia.LerEstado(Estado)!;
            Assert.Equal(new[] { Notas, Financeiro }, gravado.Favoritos);
            Assert.Equal(Notas, Assert.Single(gravado.Recentes).Referencia);
            Assert.Contains("\"abc\"", File.ReadAllText(Estado)); // as sessões do cim ficam

            Projeto(vm, "Financeiro").FavoritarCommand.Execute(null);
            Assert.Equal(new[] { Notas }, Cia.LerEstado(Estado)!.Favoritos);

            // o cia gravou de lá: entra o GTerm nos favoritos
            Cia.GravarFavoritos(Estado, new[] { Notas, PastaDoGTerm });
            Assert.True(await Esperar(() => Projeto(vm, "GTerm").Favorito), "o favorito gravado pelo cia não chegou");
            Assert.Equal(new[] { "Notas", "GTerm" }, Nomes(vm, MainViewModel.GrupoFavoritos));

            // pasta nova na base vira projeto
            Directory.CreateDirectory(Path.Combine(Bmsoft, "Compras"));
            Assert.True(await Esperar(() => vm.Projetos.Any(p => p.Nome == "Compras")), "a pasta nova não apareceu");
            Assert.Equal(new[] { "Compras", "Financeiro", "Notas", "GTerm" }, vm.Projetos.Select(p => p.Nome));
        }
        finally
        {
            vm.EncerrarTudo();
        }
    }

    [AvaloniaFact]
    public async Task PreferenciasDeFonteValemNaHoraEFicamGravadas()
    {
        Montar();
        var dialogos = new Dialogos { PreferenciasNovas = new Preferencias("JetBrainsMono NFM", 15, "") };
        var vm = new MainViewModel(dialogos);
        try
        {
            Assert.Equal(MainViewModel.FontePadrao, vm.Fonte);
            Assert.Equal(10, vm.TamanhoDaFonte);

            await vm.AbrirPreferenciasCommand.ExecuteAsync(null);

            Assert.StartsWith("JetBrainsMono NFM,", vm.Fonte);
            Assert.Equal(15, vm.TamanhoDaFonte);
            Assert.Equal(20, vm.TamanhoEmPixels); // em pontos, como no Windows Terminal
            Assert.Equal("JetBrainsMono NFM", WorkspaceStore.Load().Fonte);
            Assert.Equal(15, WorkspaceStore.Load().TamanhoDaFonte);
        }
        finally
        {
            vm.EncerrarTudo();
        }
    }

    /// <summary>
    /// Ctrl+=, Ctrl+-, Ctrl+0 e Ctrl+roda em cima do terminal mudam a fonte, como no Windows
    /// Terminal; é o tamanho das Preferências, e fica gravado. Ctrl+Shift+- é do terminal.
    /// </summary>
    [AvaloniaFact]
    public async Task CtrlMaisEMenosMudamAFonte()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            void Tecla(Key tecla, PhysicalKey fisica, RawInputModifiers mais = RawInputModifiers.None)
            {
                janela.KeyPress(tecla, RawInputModifiers.Control | mais, fisica, null);
                Dispatcher.UIThread.RunJobs();
            }

            Tecla(Key.OemPlus, PhysicalKey.Equal);
            Assert.Equal(11, vm.TamanhoDaFonte);
            Tecla(Key.Add, PhysicalKey.NumPadAdd);
            Assert.Equal(12, vm.TamanhoDaFonte);
            Assert.Equal(12, WorkspaceStore.Load().TamanhoDaFonte);
            Tecla(Key.OemMinus, PhysicalKey.Minus);
            Assert.Equal(11, vm.TamanhoDaFonte);
            Tecla(Key.OemMinus, PhysicalKey.Minus, RawInputModifiers.Shift);
            Assert.Equal(11, vm.TamanhoDaFonte);
            Tecla(Key.D0, PhysicalKey.Digit0);
            Assert.Equal(10, vm.TamanhoDaFonte);
            for (var i = 0; i < 10; i++) Tecla(Key.Subtract, PhysicalKey.NumPadSubtract);
            Assert.Equal(8, vm.TamanhoDaFonte); // o mínimo das Preferências

            // a roda só com o mouse em cima do terminal; a de um touchpad chega em frações
            var financeiro = vm.Selecionado!;
            await financeiro.IniciarCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            var terminal = janela.GetVisualDescendants().OfType<TerminalControl>().First(t => t.IsEffectivelyVisible);
            var meio = terminal.TranslatePoint(new Point(terminal.Bounds.Width / 2, terminal.Bounds.Height / 2), janela)!.Value;
            void Roda(double quanto)
            {
                janela.MouseWheel(meio, new Vector(0, quanto), RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
            }

            Roda(1);
            Assert.Equal(9, vm.TamanhoDaFonte);
            Assert.Equal(12, terminal.FontSize); // 9 pontos são 12 px
            // texto em tons de cinza, como no Windows Terminal: o ClearType saía fino e com franjas
            Assert.Equal(Avalonia.Media.TextRenderingMode.Antialias, Avalonia.Media.RenderOptions.GetTextRenderingMode(terminal.Children[0]));
            Roda(0.5);
            Assert.Equal(9, vm.TamanhoDaFonte);
            Roda(0.5);
            Assert.Equal(10, vm.TamanhoDaFonte);
            Roda(-1);
            Assert.Equal(9, vm.TamanhoDaFonte);
            Assert.Equal(9, WorkspaceStore.Load().TamanhoDaFonte);
        }
        finally
        {
            vm.EncerrarTudo();
        }
    }

    [AvaloniaFact]
    public async Task PastaQueSumiuViraAvisoEmVezDeDerrubarOApp()
    {
        Montar();
        var vm = new MainViewModel(new Dialogos());
        try
        {
            Directory.Delete(Financeiro, true);
            await vm.Selecionado!.IniciarCommand.ExecuteAsync(null);

            Assert.Contains("Pasta não encontrada", vm.Aviso);
            Assert.Empty(vm.Sessoes);
        }
        finally
        {
            vm.EncerrarTudo();
        }
    }

    /// <summary>
    /// Aberto de dentro de uma sessão do Claude, o app não repassa aos shells o que herdou
    /// dela: foi o que deixou o prompt e o Claude sem cor depois de uma atualização.
    /// </summary>
    [Theory]
    [InlineData("NO_COLOR", true)]
    [InlineData("CLAUDECODE", true)]
    [InlineData("CLAUDE_CODE_CHILD_SESSION", true)]
    [InlineData("CLAUDE_CONFIG_DIR", true)]
    [InlineData("GTERM_ESTADO", true)]
    [InlineData("GTERM_HOME", false)]
    [InlineData("PATH", false)]
    [InlineData("POSH_THEMES_PATH", false)]
    public void SoAHerancaDoClaudeSaiDoAmbiente(string nome, bool herdada) =>
        Assert.Equal(herdada, ClaudeHooks.Herdada(nome));

    /// <summary>
    /// A cor é do projeto, a da aba: sem escolha, tirada do nome como no GTest; escolhida na
    /// paleta da aba, vale na hora e fica gravada. A tela das preferências abre com as contas.
    /// </summary>
    [AvaloniaFact]
    public void CorDaAbaVemDoNomeOuDaPaletaEFicaGravada()
    {
        var conta = Path.Combine(_raiz, ".claude-teste");
        Directory.CreateDirectory(conta);
        File.WriteAllText(Path.Combine(conta, ".credentials.json"), """{"claudeAiOauth":{"subscriptionType":"pro"}}""");
        Assert.Equal("PRO", ClaudeHooks.Plano(conta));

        // o plano do perfil vale mais que o das credenciais, que fica velho depois de um upgrade
        File.WriteAllText(Path.Combine(conta, ".claude.json"),
            """{"oauthAccount":{"emailAddress":"equipe@exemplo.com","organizationType":"claude_team"}}""");
        Assert.Equal("equipe@exemplo.com", ClaudeHooks.Identificar(conta).Rotulo(conta));
        Assert.Equal("TEAM", ClaudeHooks.Plano(conta));

        // a mesma conta do GTest: soma dos caracteres do nome, na paleta dos grupos do GRepos
        Assert.Equal(GroupPalette.Cores["Financeiro".Sum(c => c) % GroupPalette.Cores.Length], GroupPalette.DoNome("Financeiro"));

        Montar();
        var vm = new MainViewModel(new Dialogos());
        Assert.All(vm.Projetos, p => Assert.Equal(GroupPalette.DoNome(p.Nome), p.CorHex));
        Assert.Empty(WorkspaceStore.Load().Projetos); // cor automática não precisa ser lembrada

        var notas = Projeto(vm, "Notas");
        vm.MudarCor(notas, "#db4c9b");
        Assert.Equal("#DB4C9B", notas.CorHex);
        vm.MudarCor(notas, "não é cor"); // ignorado
        Assert.Equal("#DB4C9B", notas.CorHex);

        Assert.Equal("#DB4C9B", Assert.Single(WorkspaceStore.Load().Projetos).Cor);
        Assert.Equal("#DB4C9B", Projeto(new MainViewModel(new Dialogos()), "Notas").CorHex);

        // as configurações, como as do GNotas: cada seção montada, com as contas na do Claude Code
        // e a versão e as notas dela no Sobre
        var padrao = ClaudeHooks.PastaDaConta(null);
        var tela = new ConfiguracoesWindow(new Preferencias("", 13, ""), new[] { padrao, conta }, vm);
        try
        {
            tela.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Configurações", tela.Title);
            Assert.Equal("Terminal", tela.Secao);
            foreach (var secao in ConfiguracoesWindow.Secoes)
            {
                tela.Secao = secao;
                Dispatcher.UIThread.RunJobs();
                var textos = tela.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
                Assert.Contains(secao, textos);
                if (secao == "Claude Code") Assert.Contains(conta, textos);
                if (secao == "Sobre")
                {
                    Assert.Contains(vm.Versao, textos);
                    Assert.Contains("Procurar atualização", textos);
                    Assert.Contains(textos, t => t?.StartsWith("1.0.0.", StringComparison.Ordinal) == true); // as notas da versão
                }
                Foto(tela, "config-" + secao.ToLowerInvariant().Replace(' ', '-') + ".png");
            }

            // horário limite errado não fecha: volta à seção dele com o erro
            tela.Secao = "Claude Code";
            Dispatcher.UIThread.RunJobs();
            var horario = tela.GetVisualDescendants().OfType<TextBox>().Single(t => t.Watermark == "Ex.: 17:45");
            var salvar = tela.GetVisualDescendants().OfType<Button>()
                .Single(b => Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(b).OfType<TextBlock>().Any(t => t.Text == "Salvar"));
            void Salvar() => salvar.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            horario.Text = "25:00";
            Dispatcher.UIThread.RunJobs(); // o TextChanged do Avalonia chega depois, postado
            tela.Secao = "Terminal";
            Salvar();
            Dispatcher.UIThread.RunJobs();
            Assert.True(tela.IsVisible);
            Assert.Equal("Claude Code", tela.Secao);
            var errado = tela.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Use hora e minuto, como 17:45.");
            Assert.True(errado.IsVisible);
            Foto(tela, "config-horario-errado.png");

            horario.Text = "9:30";
            Dispatcher.UIThread.RunJobs();
            Assert.False(errado.IsVisible);
            Salvar();
            Dispatcher.UIThread.RunJobs();
            Assert.False(tela.IsVisible);
        }
        finally
        {
            tela.Close();
        }
    }

    /// <summary>
    /// Dois projetos abertos, um fora da vista (sem tela para se medir). Ele termina um
    /// comando sem ninguém olhando: o nome fica marcado e o título da janela avisa, até o
    /// projeto ser visto. De quebra, o segundo terminal e a ordem dos abertos.
    /// </summary>
    [AvaloniaFact]
    public async Task ProjetoForaDaVistaChamaAtencao()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            vm.JanelaAtiva = true;

            var notas = Projeto(vm, "Notas");
            var financeiro = Projeto(vm, "Financeiro");
            await notas.IniciarCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            await financeiro.IniciarCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(financeiro, vm.Selecionado);
            Assert.Equal(new[] { notas, financeiro }, vm.Abertos);
            Assert.Equal(new[] { false, true }, vm.Abertos.Select(p => p.AVista));

            var oculta = notas.Sessao!;
            Assert.True(await Esperar(() => Tela(oculta).Contains("/delphi-writer")), "o Claude do projeto que não está à vista não subiu");
            Assert.True(await Esperar(() => Tela(financeiro.Sessao!).Contains("/delphi-writer")), "o Claude do projeto à vista não subiu");
            Assert.Equal(financeiro.Sessao!.Modelo.Terminal.Cols, oculta.Modelo.Terminal.Cols);

            // embaixo das abas, os botões da aba da frente: no lugar do menu dela
            var barra = janela.FindControl<Border>("BarraDaAba")!;
            Button Botao(string texto) => barra.GetVisualDescendants().OfType<Button>()
                .Single(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == texto));
            Assert.True(barra.IsVisible);
            Assert.Same(financeiro, vm.AbaAtiva);
            Assert.Same(financeiro.EncerrarCommand, Botao("Encerrar o Claude").Command);
            Assert.Same(financeiro.PedidoCommand, Botao("Pedido…").Command);
            Assert.Null(janela.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("aba")).ContextMenu);

            // o Claude termina a resposta no projeto que ninguém está olhando: o que o hook
            // faria é gravar "concluido" no arquivo da sessão. Enquanto roda, não pede nada
            oculta.Modelo.Send("echo concluido> \"%GTERM_ESTADO%\"\r");
            Assert.False(notas.PedeAtencao);
            Assert.True(await Esperar(() => notas.PedeAtencao), "o projeto fora da vista não chamou atenção");
            Assert.Equal("GTerm — Notas espera por você", vm.Titulo);
            Assert.False(financeiro.PedeAtencao);

            // segundo terminal do projeto à vista: outro shell, embaixo do principal, e o
            // projeto passa a ser lembrado no workspace
            Assert.True(vm.PodeAuxiliar);
            await vm.AlternarAuxiliarCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.AuxiliarVisivel);
            Assert.True(Assert.Single(WorkspaceStore.Load().Projetos).Auxiliar);
            var pilula = janela.GetVisualDescendants().OfType<Button>().Single(b => b.Command == vm.AlternarAuxiliarCommand);
            Assert.Contains("destacado", pilula.Classes); // a pílula do canto fica acesa
            var auxiliar = financeiro.AuxiliarSessao!;
            Assert.True(await Esperar(() => Tela(auxiliar).Contains(Path.GetFileName(Financeiro) + ">")), "o segundo terminal não subiu");
            Foto(janela, "auxiliar.png");
            var grupos = janela.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("grupo")).ToList();
            Assert.NotEmpty(grupos);
            Assert.All(grupos, b => Assert.True(b.IsEffectivelyEnabled, "título de grupo desabilitado"));
            Assert.All(grupos, b => Assert.Equal(1, b.Opacity));

            // ir até o projeto é vê-lo: a marca sai, e ele não tem segundo terminal
            vm.SelecionarVizinho(-1);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(notas, vm.Selecionado);
            Assert.Equal(new[] { true, false }, vm.Abertos.Select(p => p.AVista));
            Assert.False(notas.PedeAtencao);
            Assert.Equal("GTerm", vm.Titulo);
            Assert.False(vm.AuxiliarVisivel);
            Assert.DoesNotContain("destacado", pilula.Classes);

            // a barra troca com a aba; a cor sai da paleta do botão dela
            Assert.Same(notas.EncerrarCommand, Botao("Encerrar o Claude").Command);
            var cor = janela.FindControl<Button>("CorDaAba")!;
            cor.Flyout!.ShowAt(cor);
            Dispatcher.UIThread.RunJobs();
            var paleta = (PaletaDeCores)((Flyout)cor.Flyout).Content!;
            Assert.Contains("#DB4C9B", PaletaDeCores.Cores);
            Assert.Equal(PaletaDeCores.Cores.Count, paleta.GetVisualDescendants().OfType<Border>().Count(b => b.Child is Border));
            var corDoFinanceiro = financeiro.CorHex;
            paleta.Escolher("#DB4C9B");
            Assert.Equal("#DB4C9B", notas.CorHex);
            Assert.Equal(corDoFinanceiro, financeiro.CorHex); // só a da frente muda

            // o clique na aba traz o projeto de volta, com o segundo terminal dele
            financeiro.MostrarCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(financeiro, vm.Selecionado);
            Assert.True(vm.AuxiliarVisivel);

            // a moldura do cartão do terminal é da cor do projeto da aba à frente, a mesma do
            // contorno da ficha dela; a aba de trás não tem cor no contorno
            static (Avalonia.Media.Color, double) Tom(Avalonia.Media.IBrush? b) =>
                (((Avalonia.Media.ISolidColorBrush)b!).Color, b.Opacity);
            var moldura = janela.FindControl<Border>("MolduraDaAba")!;
            Assert.True(moldura.IsEffectivelyVisible);
            Assert.Equal((Avalonia.Media.Color.Parse(financeiro.CorHex), 0.55), Tom(moldura.BorderBrush));
            Assert.Equal(Tom(moldura.BorderBrush), Tom(financeiro.BordaDaAba));
            Assert.Equal(Avalonia.Media.Brushes.Transparent, notas.BordaDaAba);
            Assert.Equal(new CornerRadius(10), janela.FindControl<Border>("Cartao")!.CornerRadius);

            // os botões do cabeçalho ficam quietos, só com o ícone na cor, até o mouse chegar
            Assert.All(barra.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible),
                b => Assert.Contains("quieta", b.Classes));
            var retomar = Botao("Retomar");
            var presenter = retomar.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
            Assert.Equal(Avalonia.Media.Colors.Transparent, ((Avalonia.Media.ISolidColorBrush)presenter.Background!).Color);
            Assert.True(janela.TryFindResource("Green", janela.ActualThemeVariant, out var verde));
            Assert.True(janela.TryFindResource("TextDim", janela.ActualThemeVariant, out var apagado));
            var textos = retomar.GetVisualDescendants().OfType<TextBlock>().ToList();
            Assert.Same(verde, textos.Single(t => t.Classes.Contains("glifo")).Foreground);
            Assert.Same(apagado, textos.Single(t => t.Text == "Retomar").Foreground);

            // o segundo terminal tem o cartão dele, com o cabeçalho que diz o que é e de onde
            var cabecalho = janela.GetVisualDescendants().OfType<Border>()
                .Single(b => b.Classes.Contains("cabecalho") && b.IsEffectivelyVisible);
            Assert.Equal(new[] { "Terminal", Financeiro },
                cabecalho.GetVisualDescendants().OfType<TextBlock>().Where(t => !t.Classes.Contains("glifo")).Select(t => t.Text));
            Foto(janela, "abas.png");
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// Fechar o segundo terminal mata um shell: só com confirmação. Encerrar o principal
    /// leva o segundo junto. O cim sem conta informada fica com a única conta à parte.
    /// </summary>
    [AvaloniaFact]
    public async Task SegundoTerminalSoFechaComConfirmacao()
    {
        Montar();
        var dialogos = new Dialogos();
        var vm = new MainViewModel(dialogos);
        try
        {
            var p = vm.Selecionado!;
            Assert.False(vm.PodeAuxiliar); // sem o terminal do projeto não há segundo
            await p.IniciarCommand.ExecuteAsync(null);

            await vm.AlternarAuxiliarCommand.ExecuteAsync(null);
            Assert.True(vm.AuxiliarVisivel);
            Assert.Equal(0, dialogos.Perguntas); // abrir não pergunta nada

            await vm.AlternarAuxiliarCommand.ExecuteAsync(null);
            Assert.True(vm.AuxiliarVisivel);
            Assert.Equal(1, dialogos.Perguntas);

            dialogos.Resposta = true;
            await p.EncerrarCommand.ExecuteAsync(null);
            Assert.Empty(vm.Sessoes);
            Assert.Empty(vm.Auxiliares); // o segundo terminal vai junto com o do projeto
            Assert.False(vm.HaTerminalRodando);
            Assert.True(vm.MostrarParado);
        }
        finally
        {
            vm.EncerrarTudo();
        }

        var bm = Path.Combine(_raiz, ".claude-bm");
        Assert.Equal(bm, ClaudeHooks.ContaDoProjeto("", "cim Financeiro -SemMenu", new[] { bm }));
        Assert.Equal("", ClaudeHooks.ContaDoProjeto("", "cim", new[] { bm, bm + "2" })); // duas: não dá para adivinhar
        Assert.Equal("", ClaudeHooks.ContaDoProjeto("", "cia Financeiro", new[] { bm }));
        Assert.Equal(@"C:\outra", ClaudeHooks.ContaDoProjeto(@"C:\outra", "cim", new[] { bm }));
    }

    private sealed class Dialogos : IDialogService
    {
        public bool Resposta;
        public int Perguntas;
        public string? Pergunta;
        public string? Texto;
        public Preferencias? PreferenciasNovas;

        public Task<bool> ConfirmAsync(string title, string message)
        {
            Perguntas++;
            Pergunta = message;
            return Task.FromResult(Resposta);
        }

        public Task<string?> PromptAsync(string title, string label) => Task.FromResult(Texto);

        public Task<Preferencias?> PreferenciasAsync(Preferencias atuais, IReadOnlyList<string> contas) =>
            Task.FromResult(PreferenciasNovas);

        public GrupoEscolhido? GrupoNovo;
        public IReadOnlyList<GrupoNaArvore>? PaisOferecidos;
        public string? CorSugerida;

        public Task<GrupoEscolhido?> GrupoAsync(string titulo, string nome, string cor, string? paiId,
            IReadOnlyList<GrupoNaArvore>? pais)
        {
            PaisOferecidos = pais;
            CorSugerida = cor;
            return Task.FromResult(GrupoNovo);
        }
    }

    // ------------------------------------------------------------ organizar a árvore

    private static GrupoDaArvore Titulo(MainViewModel vm, string nome) =>
        vm.Linhas.OfType<GrupoDaArvore>().Single(g => g.Titulo == nome);

    private static string[] Rotulos(MenuFlyout menu) =>
        menu.Items.OfType<MenuItem>().Select(m => (string)m.Header!).ToArray();

    /// <summary>
    /// Grupos e subgrupos dos projetos: os do usuário ficam acima das bases, o subgrupo recua
    /// e aparece antes dos projetos do pai, e a contagem é de tudo abaixo. O projeto sai da
    /// base, continua nos Favoritos e volta ao lugar quando o grupo some. Tudo fica gravado.
    /// </summary>
    [AvaloniaFact]
    public void GruposESubgruposDosProjetos()
    {
        Montar();
        var dialogos = new Dialogos();
        var vm = new MainViewModel(dialogos);
        Titulo(vm, "DBISAM").AlternarCommand.Execute(null);
        Titulo(vm, "Private").AlternarCommand.Execute(null);

        var fiscal = vm.CriarGrupo("Fiscal", "#E07B00");
        var nfe = vm.CriarGrupo("NFe", null, fiscal);
        Assert.Equal(new[] { "Favoritos", "Recentes", "Fiscal", "NFe", "DBISAM", "Private" }, Titulos(vm));
        Assert.Equal(0, Titulo(vm, "Fiscal").Nivel);
        Assert.Equal(1, Titulo(vm, "NFe").Nivel);

        var financeiro = Projeto(vm, "Financeiro");
        var notas = Projeto(vm, "Notas");
        vm.MoverProjeto(notas, nfe);
        vm.MoverProjeto(financeiro, fiscal);
        Assert.Equal(new[] { "Notas" }, Nomes(vm, nfe));
        Assert.Equal(new[] { "Financeiro" }, Nomes(vm, fiscal));
        Assert.Empty(Nomes(vm, "base:" + Bmsoft));
        Assert.Equal(new[] { "Financeiro" }, Nomes(vm, MainViewModel.GrupoFavoritos)); // favorito continua favorito
        Assert.Equal(2, Titulo(vm, "Fiscal").Contagem);
        Assert.Equal(1, Titulo(vm, "NFe").Contagem);
        Assert.Equal(0, Titulo(vm, "DBISAM").Contagem);
        Assert.True(vm.Linhas.OfType<LinhaDoProjeto>().Single(l => l.Grupo == nfe).Recuo.Left >
                    vm.Linhas.OfType<LinhaDoProjeto>().Single(l => l.Grupo == fiscal).Recuo.Left);

        // subgrupo na base: DBISAM recebe grupo como um grupo qualquer, e o nome não muda
        var ferramentas = vm.CriarGrupo("Ferramentas", null, "base:" + Bmsoft);
        Assert.Equal(new[] { "Favoritos", "Recentes", "Fiscal", "NFe", "DBISAM", "Ferramentas", "Private" }, Titulos(vm));
        Assert.Equal(1, Titulo(vm, "Ferramentas").Nivel);
        vm.AtualizarGrupo("base:" + Bmsoft, "Outro nome", "#DB4C9B", null);
        Assert.Equal("#DB4C9B", ((Avalonia.Media.ISolidColorBrush)Titulo(vm, "DBISAM").Cor).Color.ToString().ToUpperInvariant().Replace("#FF", "#"));

        // recolher o grupo esconde o que está abaixo, e a escolha fica gravada
        Titulo(vm, "Fiscal").AlternarCommand.Execute(null);
        Assert.Equal(new[] { "Favoritos", "Recentes", "Fiscal", "DBISAM", "Ferramentas", "Private" }, Titulos(vm));
        Assert.Equal(2, Titulo(vm, "Fiscal").Contagem);

        // chegar num grupo recolhido abre ele
        vm.MoverProjeto(Projeto(vm, "GTerm"), fiscal);
        Assert.Equal(new[] { "Financeiro", "GTerm" }, Nomes(vm, fiscal));

        // abrindo de novo: o workspace guardou tudo
        var outra = new MainViewModel(new Dialogos());
        Assert.Contains("Ferramentas", Titulos(outra));
        Assert.Equal(new[] { "Financeiro", "GTerm" }, Nomes(outra, fiscal));
        Assert.Equal(new[] { "Notas" }, Nomes(outra, nfe));

        // um grupo não vai para dentro de um descendente
        var ws = WorkspaceStore.Load();
        Assert.False(GrupoArvore.PodeFicarDentro(ws.Grupos, fiscal, nfe));
        vm.AtualizarGrupo(fiscal, "Fiscal", "#E07B00", nfe);
        Assert.Null(WorkspaceStore.Load().Grupos.Single(g => g.Id == fiscal).PaiId);

        // excluir sobe um nível: o subgrupo e os projetos vão para o pai
        vm.RemoverGrupo(nfe);
        Assert.Equal(new[] { "Financeiro", "GTerm", "Notas" }, Nomes(vm, fiscal));

        // e sem pai voltam para a base
        vm.RemoverGrupo(fiscal);
        Assert.Equal(new[] { "Financeiro", "Notas" }, Nomes(vm, "base:" + Bmsoft));
        Assert.Equal(new[] { "GTerm" }, Nomes(vm, "base:" + Particular));
        Assert.DoesNotContain("Fiscal", Titulos(vm));
    }

    /// <summary>O grupo novo nasce numa cor livre; o subgrupo, na cor do pai, e o diálogo oferece os pais.</summary>
    [AvaloniaFact]
    public async Task GrupoNovoEscolheACorPeloDialogo()
    {
        Montar();
        var dialogos = new Dialogos { GrupoNovo = new GrupoEscolhido("Fiscal", "#D93F3F", null) };
        var vm = new MainViewModel(dialogos);

        var fiscal = await vm.NovoGrupoAsync(null);
        Assert.NotNull(fiscal);
        Assert.Equal("#1F9D55", dialogos.CorSugerida); // azul e roxo são das bases
        Assert.Contains(dialogos.PaisOferecidos!, g => g.Grupo.Nome == "DBISAM");

        dialogos.GrupoNovo = new GrupoEscolhido("NFe", "#D93F3F", fiscal);
        await vm.NovoGrupoAsync(fiscal);
        Assert.Equal("#D93F3F", dialogos.CorSugerida);
        Assert.Contains("NFe", Titulos(vm));

        dialogos.GrupoNovo = null;
        Assert.Null(await vm.NovoGrupoAsync(null)); // cancelou

        // o diálogo de verdade abre com os pais e a paleta
        var todos = WorkspaceStore.Load().Grupos;
        var tela = new GrupoWindow("Editar grupo", "Fiscal", "#D93F3F", null, GrupoArvore.EmOrdem(todos));
        tela.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(tela.GetVisualDescendants().OfType<SeletorDeCor>(), s => s.Cor == "#D93F3F");
        Assert.Contains(tela.GetVisualDescendants().OfType<ComboBox>(), c => c.ItemCount == todos.Count + 1);
        tela.Close();
    }

    /// <summary>
    /// Soltar um projeto num subgrupo remonta a árvore, e a linha escolhida muda de lugar a cada
    /// passo: a lista não pode rolar atrás desses lugares velhos. Ela fica onde estava, com o
    /// projeto à vista no subgrupo. A escolha pelas setas ou pela aba continua trazendo a linha.
    /// </summary>
    [AvaloniaFact]
    public void SoltarNumSubgrupoNaoRolaALista()
    {
        Montar();
        for (var i = 1; i <= 30; i++)
        {
            var pasta = Path.Combine(Bmsoft, $"Modulo{i:00}");
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, "Modulo.dpr"), "");
        }
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            if (Titulo(vm, "DBISAM").Recolhido) Titulo(vm, "DBISAM").AlternarCommand.Execute(null);
            var sub = vm.CriarGrupo("Sub", "#1F9D55", vm.CriarGrupo("Fiscal", "#E07B00"));
            vm.MoverProjeto(Projeto(vm, "Modulo01"), sub);
            Dispatcher.UIThread.RunJobs();
            var lista = janela.FindControl<ListBox>("Lista")!;
            var rolagem = lista.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(rolagem.Extent.Height > rolagem.Viewport.Height * 1.5); // a lista rola

            Control Item(Func<LinhaDaArvore, bool> qual) => janela.GetVisualDescendants().OfType<ListBoxItem>()
                .First(i => i.IsVisible && i.DataContext is LinhaDaArvore l && qual(l));
            Control Linha(string nome) => Item(l => l is LinhaDoProjeto p && p.Projeto.Nome == nome);
            Point Em(Control c, double y) => c.TranslatePoint(new Point(80, y), janela)!.Value;
            bool AVista(Control c) => c.TranslatePoint(default, lista) is { } p &&
                                      p.Y >= 0 && p.Y + c.Bounds.Height <= rolagem.Viewport.Height + 0.5;

            void Arrastar(Point de, Point para)
            {
                janela.MouseDown(de, MouseButton.Left);
                for (var y = de.Y - 4; y > para.Y; y -= 4)
                {
                    janela.MouseMove(new Point(de.X, y), RawInputModifiers.LeftMouseButton);
                    Dispatcher.UIThread.RunJobs();
                }
                janela.MouseMove(para, RawInputModifiers.LeftMouseButton);
                janela.MouseUp(para, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
            }

            // no título do subgrupo; antes, a lista descia até o fim e voltava, e o Sub saía da vista
            Arrastar(Em(Linha("Modulo10"), 13), Em(Item(l => l is GrupoDaArvore { Titulo: "Sub" }), 13));
            Assert.Equal(new[] { "Modulo01", "Modulo10" }, Nomes(vm, sub));
            Assert.Equal(0, rolagem.Offset.Y);
            Assert.True(AVista(lista.ContainerFromItem(lista.SelectedItem!)!));

            // em cima de um projeto dele: entra no subgrupo pelo nome, não onde caiu
            Arrastar(Em(Linha("Modulo12"), 13), Em(Linha("Modulo01"), 4));
            Assert.Equal(new[] { "Modulo01", "Modulo10", "Modulo12" }, Nomes(vm, sub));
            Assert.Equal(0, rolagem.Offset.Y);

            // a escolha pela aba traz a linha lá de baixo, e as setas não a deixam sair da vista
            vm.Ver(Projeto(vm, "Modulo29"));
            Dispatcher.UIThread.RunJobs();
            Assert.True(rolagem.Offset.Y > 0);
            Assert.True(AVista(Linha("Modulo29")));
            lista.ContainerFromItem(lista.SelectedItem!)!.Focus();
            for (var k = 0; k < 4; k++)
            {
                janela.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
                janela.KeyRelease(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.Equal("Modulo25", vm.Selecionado?.Nome);
            Assert.True(AVista(lista.ContainerFromItem(lista.SelectedItem!)!));
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// Arrastar com o mouse de verdade: para o título de um grupo, para em cima de um projeto
    /// dele, para Ocultos e de volta. No grupo e na base o projeto fica pelo nome, como no
    /// GRepos, e o grupo que recebe acende enquanto o botão está apertado. Soltar no mesmo
    /// lugar não muda nada. O título do grupo arrasta sem recolher.
    /// </summary>
    [AvaloniaFact]
    public void ArrastarProjetosEGruposNaArvore()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            Titulo(vm, "DBISAM").AlternarCommand.Execute(null);
            Titulo(vm, "Private").AlternarCommand.Execute(null);
            var fiscal = vm.CriarGrupo("Fiscal", "#E07B00");
            var soltos = vm.CriarGrupo("Soltos", "#1F9D55");
            Dispatcher.UIThread.RunJobs();

            Control Item(Func<LinhaDaArvore, bool> qual) => janela.GetVisualDescendants().OfType<ListBoxItem>()
                .Single(i => i.DataContext is LinhaDaArvore l && qual(l));
            Point Meio(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), janela)!.Value;
            Point Cima(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, 4), janela)!.Value;
            Point Baixo(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height - 4), janela)!.Value;
            Control Linha(string grupo, string nome) =>
                Item(l => l is LinhaDoProjeto p && p.Grupo == grupo && p.Projeto.Nome == nome);
            Control Grupo(string nome) => Item(l => l is GrupoDaArvore g && g.Titulo == nome);

            void Arrastar(Point de, Point para, Action? noCaminho = null)
            {
                janela.MouseDown(de, MouseButton.Left);
                janela.MouseMove(new Point(de.X, de.Y + (para.Y > de.Y ? 8 : -8)), RawInputModifiers.LeftMouseButton);
                janela.MouseMove(para, RawInputModifiers.LeftMouseButton);
                Dispatcher.UIThread.RunJobs();
                noCaminho?.Invoke();
                janela.MouseUp(para, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
            }

            // para o título: o grupo acende enquanto o botão está apertado
            Arrastar(Meio(Linha("base:" + Bmsoft, "Notas")), Meio(Grupo("Fiscal")),
                () => Assert.True(Titulo(vm, "Fiscal").AlvoDeSoltar));
            Assert.False(Titulo(vm, "Fiscal").AlvoDeSoltar);
            Assert.Equal(new[] { "Notas" }, Nomes(vm, fiscal));
            Assert.Equal(new[] { "Financeiro" }, Nomes(vm, "base:" + Bmsoft));

            // na metade de baixo de outro projeto: entra no grupo, que acende, e fica pelo nome,
            // antes dele. O traço entre as linhas é dos Favoritos: aqui não há lugar a escolher
            Arrastar(Meio(Linha("base:" + Bmsoft, "Financeiro")), Baixo(Linha(fiscal, "Notas")), () =>
            {
                Assert.True(Titulo(vm, "Fiscal").AlvoDeSoltar);
                Assert.All(vm.Linhas.OfType<LinhaDoProjeto>(), l => Assert.False(l.SoltarAntes || l.SoltarDepois));
            });
            Assert.Equal(new[] { "Financeiro", "Notas" }, Nomes(vm, fiscal));
            Assert.Equal(new[] { "Financeiro", "Notas" }, Nomes(new MainViewModel(new Dialogos()), fiscal));

            // dentro do grupo não há o que mudar
            Arrastar(Meio(Linha(fiscal, "Notas")), Cima(Linha(fiscal, "Financeiro")));
            Assert.Equal(new[] { "Financeiro", "Notas" }, Nomes(vm, fiscal));

            // a base não aceita projeto de outra base; a dele, sim
            Arrastar(Meio(Linha("base:" + Particular, "GTerm")), Meio(Grupo("DBISAM")));
            Assert.Equal(new[] { "GTerm" }, Nomes(vm, "base:" + Particular));
            Arrastar(Meio(Linha(fiscal, "Notas")), Meio(Grupo("DBISAM")));
            Assert.Equal(new[] { "Notas" }, Nomes(vm, "base:" + Bmsoft));

            // na base também é pelo nome: quem volta para ela volta para o lugar dele, e arrastar
            // dentro dela não muda nada
            vm.MoverProjeto(Projeto(vm, "Financeiro"), "base:" + Bmsoft);
            Assert.Equal(new[] { "Financeiro", "Notas" }, Nomes(vm, "base:" + Bmsoft));
            Dispatcher.UIThread.RunJobs();
            Arrastar(Meio(Linha("base:" + Bmsoft, "Notas")), Cima(Linha("base:" + Bmsoft, "Financeiro")));
            Assert.Equal(new[] { "Financeiro", "Notas" }, Nomes(vm, "base:" + Bmsoft));

            // nos Favoritos: da base para o título ele vira favorito e fica na base também
            Arrastar(Meio(Linha("base:" + Particular, "GTerm")), Meio(Grupo("Favoritos")));
            Assert.Equal(new[] { "Financeiro", "GTerm" }, Nomes(vm, MainViewModel.GrupoFavoritos));
            Assert.Equal(new[] { "GTerm" }, Nomes(vm, "base:" + Particular));
            Assert.Equal(new[] { Financeiro, PastaDoGTerm }, Cia.LerEstado(Estado)!.Favoritos);

            // de dentro dos Favoritos para um grupo: vai para o grupo e a ordem deles não muda
            Arrastar(Meio(Linha(MainViewModel.GrupoFavoritos, "Financeiro")), Meio(Grupo("Soltos")));
            Assert.Equal(new[] { "Financeiro" }, Nomes(vm, soltos));
            Assert.Equal(new[] { "Financeiro", "GTerm" }, Nomes(vm, MainViewModel.GrupoFavoritos));

            // o título do grupo arrasta: vira subgrupo do outro, sem recolher nem abrir nada
            var aberto = Titulo(vm, "Soltos").Recolhido;
            Arrastar(Meio(Grupo("Soltos")), Meio(Grupo("Fiscal")));
            Assert.Equal(fiscal, WorkspaceStore.Load().Grupos.Single(g => g.Id == soltos).PaiId);
            Assert.Equal(1, Titulo(vm, "Soltos").Nivel);
            Assert.Equal(aberto, Titulo(vm, "Soltos").Recolhido);

            // o título da base não arrasta
            Arrastar(Meio(Grupo("Private")), Meio(Grupo("Fiscal")));
            Assert.Equal(0, Titulo(vm, "Private").Nivel);

            // clicar continua sendo clique: o título recolhe, a linha escolhe
            var titulo = Meio(Grupo("Fiscal"));
            janela.MouseDown(titulo, MouseButton.Left);
            janela.MouseUp(titulo, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.True(Titulo(vm, "Fiscal").Recolhido);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// Retomar é para digitar: com o clique de verdade no botão do projeto parado, que some, e
    /// com o Enter na árvore, o teclado acaba no terminal do Claude. Digitar chega ao processo.
    /// </summary>
    [AvaloniaFact]
    public async Task RetomarLevaOTecladoAoTerminal()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var financeiro = vm.Selecionado!;

            var botao = janela.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Classes.Contains("principal") && b.IsEffectivelyVisible);
            var meio = botao.TranslatePoint(new Point(botao.Bounds.Width / 2, botao.Bounds.Height / 2), janela)!.Value;
            janela.MouseDown(meio, MouseButton.Left);
            janela.MouseUp(meio, MouseButton.Left);
            Assert.True(await Esperar(() => financeiro.Sessao is { Pid: not null }));
            Dispatcher.UIThread.RunJobs();

            var foco = Assert.IsType<TerminalControl>(janela.FocusManager!.GetFocusedElement());
            Assert.True(foco.IsVisible);
            Assert.Same(financeiro.Sessao!.Modelo, foco.Model);

            // o que se digita vai direto para o Claude, sem clicar no terminal antes
            Assert.True(await Esperar(() => Tela(financeiro.Sessao!).Contains(">")), Tela(financeiro.Sessao!));
            janela.KeyTextInput("echo digitado");
            janela.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.True(await Esperar(() => Tela(financeiro.Sessao!).Contains("echo digitado")), Tela(financeiro.Sessao!));

            // com uma aba só não há para onde ir, e o Ctrl+seta continua do terminal: volta uma
            // palavra, e o X entra antes do "dois"
            Assert.False(vm.PodeTrocarDeAba);
            janela.KeyTextInput("echo um dois");
            janela.KeyPress(Key.Left, RawInputModifiers.Control, PhysicalKey.ArrowLeft, null);
            janela.KeyTextInput("X");
            janela.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.True(await Esperar(() => Tela(financeiro.Sessao!).Contains("um Xdois")), Tela(financeiro.Sessao!));

            // o mesmo com o Enter na árvore, em outro projeto
            var notas = Projeto(vm, "Notas");
            vm.Ver(notas);
            Dispatcher.UIThread.RunJobs();
            await notas.IniciarCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(notas.Sessao!.Modelo, Assert.IsType<TerminalControl>(janela.FocusManager!.GetFocusedElement()).Model);

            // com duas abas, Ctrl+← e Ctrl+→ andam por elas e dão a volta, e o teclado vai junto
            // para o terminal da que veio para a frente
            void Seta(Key tecla, RawInputModifiers mais = RawInputModifiers.None)
            {
                janela.KeyPress(tecla, RawInputModifiers.Control | mais,
                    tecla == Key.Left ? PhysicalKey.ArrowLeft : PhysicalKey.ArrowRight, null);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.True(vm.PodeTrocarDeAba);
            Assert.Equal(new[] { financeiro, notas }, vm.Abertos);
            Seta(Key.Left);
            Assert.Same(financeiro, vm.Selecionado);
            Assert.Same(financeiro.Sessao!.Modelo, Assert.IsType<TerminalControl>(janela.FocusManager!.GetFocusedElement()).Model);
            Seta(Key.Left); // da primeira para a última
            Assert.Same(notas, vm.Selecionado);
            Seta(Key.Right); // e da última para a primeira
            Assert.Same(financeiro, vm.Selecionado);
            Seta(Key.Right);
            Assert.Same(notas, vm.Selecionado);

            // com Shift é do terminal, e dentro da pesquisa é do texto: nenhum dos dois troca de aba
            Seta(Key.Left, RawInputModifiers.Shift);
            Assert.Same(notas, vm.Selecionado);
            janela.FindControl<TextBox>("CaixaDoFiltro")!.Focus();
            Seta(Key.Left);
            Assert.Same(notas, vm.Selecionado);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>Os arquivos de um /code-review, como o Claude grava: a aba é a do processo informado.</summary>
    private string MontarRevisao(int pid, string pasta, string sessao, string agente, string skill = "code-review")
    {
        var sessoes = Path.Combine(ContaDoClaude, "sessions");
        Directory.CreateDirectory(sessoes);
        File.WriteAllText(Path.Combine(sessoes, pid + ".json"), $$"""{ "pid": {{pid}}, "sessionId": "{{sessao}}", "cwd": {{Json(pasta)}} }""");

        var agentes = Path.Combine(ContaDoClaude, "projects", SessoesDoClaude.Chave(pasta), sessao, "subagents");
        Directory.CreateDirectory(agentes);
        File.WriteAllText(Path.Combine(agentes, $"agent-{agente}.forked-skill.json"), $$"""{ "skillName": "{{skill}}" }""");
        File.WriteAllText(Path.Combine(agentes, $"agent-{agente}.meta.json"), """{ "agentType": "general-purpose" }""");
        File.WriteAllText(Path.Combine(agentes, $"agent-{agente}.jsonl"), "");
        return agentes;
    }

    private static string Passo(int ferramentas) => JsonLinha("assistant", ferramentas);

    private static string JsonLinha(string tipo, int ferramentas)
    {
        var itens = string.Join(",", Enumerable.Repeat("""{"type":"tool_use","name":"Read"}""", ferramentas));
        return "{\"type\":\"" + tipo + "\",\"message\":{\"content\":[" + itens + "]}}" + Environment.NewLine;
    }

    /// <summary>
    /// A revisão pelos arquivos do Claude: rodando enquanto o agente escreve, concluída com o
    /// finished, parada com o aviso de killed ou com o silêncio longo. Os passos contam só as
    /// respostas do agente, sem a linha pela metade e sem os pedidos à API, que repetem a
    /// conversa. Agente de outra skill não conta, e a terminada há muito tempo sai da barra.
    /// </summary>
    [Fact]
    public void RevisaoLidaDosArquivosDoClaude()
    {
        const string Sessao = "11111111-2222-3333-4444-555555555555";
        var leitor = new RevisoesDoClaude();
        Revisao? Ler(DateTime? quando = null) => leitor.Ultima(ContaDoClaude, 4242, Notas, quando ?? DateTime.Now);

        Assert.Null(Ler()); // aba sem conversa conhecida

        // agente de outra skill não é revisão
        var agentes = MontarRevisao(4242, Notas, Sessao, "a0outro", "simplify");
        Assert.Null(Ler());

        File.WriteAllText(Path.Combine(agentes, "agent-a0outro.forked-skill.json"), """{ "skillName": "code-review" }""");
        var diario = Path.Combine(agentes, "agent-a0outro.jsonl");
        Assert.Equal(EstadoDaRevisao.Rodando, Ler()!.Estado);
        Assert.Equal(0, Ler()!.Passos);

        // só as respostas contam, e a linha ainda sendo gravada espera a próxima leitura
        File.AppendAllText(diario, Passo(2) + JsonLinha("api-request-blob", 9) + JsonLinha("user", 3));
        Assert.Equal(2, Ler()!.Passos);
        File.AppendAllText(diario, Passo(1).TrimEnd('\n'));
        Assert.Equal(2, Ler()!.Passos);
        File.AppendAllText(diario, "\n" + Passo(1));
        Assert.Equal(4, Ler()!.Passos);
        Assert.Equal(4, Ler()!.Passos); // relida sem novidade, não conta de novo

        // o aviso de que foi parada, no fim da conversa principal
        var conversa = Path.Combine(ContaDoClaude, "projects", SessoesDoClaude.Chave(Notas), Sessao + ".jsonl");
        File.WriteAllText(conversa, """{"content":"<output-file>tasks\\a0outro.output</output-file>\n<status>killed</status>"}""" + "\n");
        Assert.Equal(EstadoDaRevisao.Parada, Ler()!.Estado);

        // o aviso de outro agente, ou o de que terminou bem, não para esta
        File.WriteAllText(conversa, """{"content":"<output-file>tasks\\a0outro.output</output-file>\n<status>completed</status>"}""" + "\n");
        Assert.Equal(EstadoDaRevisao.Rodando, Ler()!.Estado);

        // calado por muito tempo, sem terminar: o agente morreu com o processo
        Assert.Equal(EstadoDaRevisao.Parada, Ler(DateTime.Now + RevisoesDoClaude.Silencio + TimeSpan.FromMinutes(1))!.Estado);

        // terminou: a duração é até a última escrita, e não cresce mais
        File.WriteAllText(Path.Combine(agentes, "agent-a0outro.meta.json"), """{ "finished": true }""");
        var fim = File.GetLastWriteTime(diario);
        File.SetLastWriteTime(Path.Combine(agentes, "agent-a0outro.forked-skill.json"), fim.AddMinutes(-8));
        var pronta = Ler(fim.AddMinutes(5))!;
        Assert.Equal(EstadoDaRevisao.Concluida, pronta.Estado);
        Assert.Equal(TimeSpan.FromMinutes(8), pronta.Duracao);
        Assert.Equal("8 min", RevisoesDoClaude.Tempo(pronta.Duracao));
        Assert.Equal("40 s", RevisoesDoClaude.Tempo(TimeSpan.FromSeconds(40)));

        // passado o prazo, some da barra
        Assert.Null(Ler(fim + RevisoesDoClaude.Validade + TimeSpan.FromMinutes(1)));

        // a mais nova da conversa é a que vale
        MontarRevisao(4242, Notas, Sessao, "a1nova");
        File.SetLastWriteTime(Path.Combine(agentes, "agent-a1nova.forked-skill.json"), DateTime.Now.AddMinutes(1));
        Assert.Equal("a1nova", Ler()!.Id);

        // arquivo pela metade na hora da leitura: fica o que já se sabia
        File.WriteAllText(Path.Combine(ContaDoClaude, "sessions", "4242.json"), "{ quebrado");
        Assert.Equal("a1nova", Ler()!.Id);
    }

    /// <summary>Uma revisão já encerrada, de outra conversa, com a duração dada.</summary>
    /// <param name="resultado">A última fala do agente.</param>
    /// <param name="fim">Quando terminou; sem isso, agora.</param>
    private void RevisaoAntiga(string agente, int minutos, string esforco = "xhigh", bool terminou = true,
        string resultado = "", DateTime? fim = null, string? pasta = null)
    {
        var agentes = MontarRevisao(1, pasta ?? Notas, Guid.NewGuid().ToString(), agente);
        var diario = Path.Combine(agentes, $"agent-{agente}.jsonl");
        File.WriteAllText(diario, "{\"type\":\"user\",\"message\":{\"content\":\"`" + esforco + " effort → 10 inline angles\"}}" + Environment.NewLine);
        if (resultado.Length > 0)
            File.AppendAllText(diario, System.Text.Json.JsonSerializer.Serialize(new
            {
                type = "assistant",
                message = new { content = new object[] { new { type = "thinking" }, new { type = "text", text = resultado } } },
            }) + Environment.NewLine + """{"type":"api-request-blob"}""" + Environment.NewLine);
        if (terminou) File.WriteAllText(Path.Combine(agentes, $"agent-{agente}.meta.json"), """{ "finished": true }""");
        if (fim is { } quando) File.SetLastWriteTime(diario, quando);
        File.SetLastWriteTime(Path.Combine(agentes, $"agent-{agente}.forked-skill.json"),
            File.GetLastWriteTime(diario).AddMinutes(-minutos));
    }

    /// <summary>
    /// Os commits depois da revisão vêm do reflog, sem subir o git: commit, merge, pull e fim
    /// de rebase contam, trocar de branch não, e só o que veio depois do momento dado.
    /// </summary>
    [Fact]
    public void CommitsDepoisDaRevisaoPeloReflog()
    {
        var pasta = Path.Combine(_raiz, "ComGit");
        Directory.CreateDirectory(Path.Combine(pasta, ".git", "logs"));
        var revisao = new DateTime(2026, 10, 30, 10, 0, 0, DateTimeKind.Local);

        string Linha(int minutos, string acao) =>
            $"aaa bbb GF <gf@exemplo> {new DateTimeOffset(revisao.AddMinutes(minutos)).ToUnixTimeSeconds()} -0300\t{acao}\n";

        File.WriteAllText(Path.Combine(pasta, ".git", "logs", "HEAD"),
            Linha(-5, "commit: antes da revisão") + Linha(1, "commit: depois") + Linha(2, "checkout: moving from main to x") +
            Linha(3, "commit (amend): acerto") + Linha(4, "pull: Fast-forward") + Linha(5, "merge x: Fast-forward") +
            Linha(6, "rebase (finish): returning to refs/heads/main") + Linha(7, "reset: moving to HEAD~1"));

        Assert.Equal(5, Cia.CommitsDepois(pasta, revisao));
        Assert.Equal(6, Cia.CommitsDepois(pasta, revisao.AddMinutes(-6)));
        Assert.Equal(0, Cia.CommitsDepois(pasta, revisao.AddHours(1)));
        Assert.Equal(0, Cia.CommitsDepois(Path.Combine(_raiz, "SemGit"), revisao));
    }

    /// <summary>
    /// A última revisão do projeto vem de qualquer conversa dele: a parada não conta, e a mais
    /// nova ganha. O resumo é a primeira frase da última fala do agente, sem a marcação.
    /// </summary>
    [Fact]
    public void UltimoCodeReviewDoProjeto()
    {
        var leitor = new RevisoesDoClaude();
        Assert.Null(leitor.UltimaDoProjeto(ContaDoClaude, Notas));

        RevisaoAntiga("d1", 5, terminou: false, resultado: "Interrompida.");
        Assert.Null(leitor.UltimaDoProjeto(ContaDoClaude, Notas));

        var ontem = DateTime.Now.AddDays(-1);
        RevisaoAntiga("d2", 5, resultado: "**Review scope:** `git diff` is empty. Nothing else.", fim: ontem);
        var primeira = leitor.UltimaDoProjeto(ContaDoClaude, Notas)!;
        Assert.Equal("Review scope: git diff is empty.", primeira.Resumo);
        Assert.Equal(ontem, primeira.Quando, TimeSpan.FromSeconds(1));
        Assert.Equal(0, primeira.CommitsDepois);

        RevisaoAntiga("d3", 5, resultado: "I reviewed `c54643a` (tag `1.0.0.53`, which is also `origin/main`), and there is one critical bug. At certain widths it breaks.");
        Assert.Equal("I reviewed c54643a (tag 1.0.0.53, which is also origin/main), and there is one critical bug.",
            leitor.UltimaDoProjeto(ContaDoClaude, Notas)!.Resumo);

        // revisão de outro projeto não conta para este
        RevisaoAntiga("d4", 5, resultado: "Outro.", pasta: Financeiro);
        Assert.Equal("Outro.", leitor.UltimaDoProjeto(ContaDoClaude, Financeiro)!.Resumo);
        Assert.StartsWith("I reviewed", leitor.UltimaDoProjeto(ContaDoClaude, Notas)!.Resumo);

        // sem ponto, ou comprida demais para o quadro
        Assert.Equal("sem ponto no fim", RevisoesDoClaude.PrimeiraFrase("sem ponto no fim\nsegunda linha"));
        var longa = RevisoesDoClaude.PrimeiraFrase(new string('x', 400));
        Assert.Equal(160, longa.Length);
        Assert.EndsWith("…", longa);
    }

    /// <summary>
    /// O projeto que já passou por code review, na janela de verdade: a marca verde na árvore,
    /// amarela com commit depois da revisão; projeto sem revisão fica sem marca. O quadro diz
    /// quando foi, se ainda vale e a primeira frase do resultado.
    /// </summary>
    [AvaloniaFact]
    public async Task CodeReviewDoProjetoNaArvoreENoQuadro()
    {
        Montar();
        RevisaoAntiga("e1", 8, resultado: "I reviewed `abc1234`, and there is one critical bug. At certain widths it breaks.");

        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            Titulo(vm, "DBISAM").AlternarCommand.Execute(null);
            await LerMarcas(vm);

            TextBlock Marca(string nome) => janela.GetVisualDescendants().OfType<TextBlock>().Single(t =>
                t.Classes.Contains("marcaDeRevisao") && t.DataContext is LinhaDoProjeto l &&
                l.Grupo == "base:" + Bmsoft && l.Projeto.Nome == nome);

            var notas = Projeto(vm, "Notas");
            Assert.True(Marca("Notas").IsVisible);
            Assert.False(Marca("Financeiro").IsVisible);
            Assert.DoesNotContain("desatualizada", Marca("Notas").Classes);
            Assert.Equal("code review agora · em dia", notas.DicaDaMarcaDeRevisao);

            // aparece também nos outros grupos em que o projeto está
            notas.FavoritarCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(janela.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("marcaDeRevisao") &&
                t.IsVisible && t.DataContext is LinhaDoProjeto { Grupo: MainViewModel.GrupoFavoritos });
            Foto(janela, "marca.png");

            // o quadro: quando, se ainda vale e o que achou
            vm.Ver(notas);
            Assert.True(await Esperar(() => notas.GitLido && notas.TemRevisaoAnterior));
            Dispatcher.UIThread.RunJobs();
            var quadro = Quadro(janela);
            Assert.Contains("code review agora", quadro);
            Assert.Contains("em dia", quadro);
            Assert.Contains("I reviewed abc1234, and there is one critical bug.", quadro);
            Foto(janela, "quadro-revisao.png");

            // arquivos alterados agora: o quadro avisa, mas a marca da árvore olha só os commits
            notas.Git = InfoDoGit.SemGit with { Repositorio = true, Branch = "main", Alterados = 2 };
            Assert.Equal("2 arquivos alterados", notas.SituacaoDaRevisao);
            Assert.True(notas.RevisaoForaDeDia);
            Assert.False(notas.RevisaoDesatualizada);

            // entrou commit depois: a marca fica amarela
            Directory.CreateDirectory(Path.Combine(Notas, ".git", "logs"));
            var depois = new DateTimeOffset(DateTime.Now.AddMinutes(1)).ToUnixTimeSeconds();
            File.WriteAllText(Path.Combine(Notas, ".git", "logs", "HEAD"), $"aaa bbb GF <gf@exemplo> {depois} -0300\tcommit: novo\n");
            await LerMarcas(vm);
            Assert.Equal("1 commit depois", notas.SituacaoDaRevisao);
            Assert.Contains("desatualizada", Marca("Notas").Classes);
            Assert.Equal("code review agora · 1 commit depois", notas.DicaDaMarcaDeRevisao);
            Foto(janela, "marca-amarela.png");
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// O percentual é estimado pelo tempo contra a mediana das revisões terminadas, do mesmo
    /// esforço se houver. Só sobe, passa devagar pelo fim numa revisão mais longa que as outras
    /// e nunca chega a 100 antes de ela terminar de verdade. A parada não entra na conta.
    /// </summary>
    [Fact]
    public void PercentualDaRevisaoPeloTempoDasAnteriores()
    {
        var tipico = TimeSpan.FromMinutes(10);
        int Em(double minutos) => RevisoesDoClaude.Percentual(TimeSpan.FromMinutes(minutos), tipico);

        Assert.Equal(1, Em(0));
        Assert.Equal(50, Em(5));
        Assert.Equal(90, Em(9));

        var depois = new[] { 9.5, 10, 12, 15, 20, 60, 600 }.Select(Em).ToArray();
        Assert.Equal(depois.OrderBy(p => p), depois);
        Assert.True(depois[0] >= 90);
        Assert.Equal(99, depois[^1]);

        // sem nenhuma terminada, o valor padrão
        const string Sessao = "33333333-4444-5555-6666-777777777777";
        var leitor = new RevisoesDoClaude();
        Revisao Nova(string agente, string esforco)
        {
            var agentes = MontarRevisao(7777, Notas, Sessao, agente);
            File.WriteAllText(Path.Combine(agentes, $"agent-{agente}.jsonl"),
                "{\"type\":\"user\",\"message\":{\"content\":\"`" + esforco + " effort → dedup\"}}" + Environment.NewLine);
            File.SetLastWriteTime(Path.Combine(agentes, $"agent-{agente}.forked-skill.json"), DateTime.Now.AddMinutes(1));
            return leitor.Ultima(ContaDoClaude, 7777, Notas, DateTime.Now)!;
        }

        var primeira = Nova("b0primeira", "xhigh");
        Assert.Equal(RevisoesDoClaude.SemHistorico, primeira.Tipico);
        Assert.Equal(0, primeira.Amostras);

        // a mediana das terminadas do mesmo esforço: nem a de outro esforço, nem a parada
        RevisaoAntiga("b1", 4);
        RevisaoAntiga("b2", 6);
        RevisaoAntiga("b3", 20);
        RevisaoAntiga("b4", 1, "medium");
        RevisaoAntiga("b5", 90, terminou: false);
        var segunda = Nova("b6segunda", "xhigh");
        Assert.Equal(TimeSpan.FromMinutes(6), segunda.Tipico);
        Assert.Equal(3, segunda.Amostras);

        // número par de amostras: a média das duas do meio
        RevisaoAntiga("b7", 8);
        Assert.Equal(TimeSpan.FromMinutes(7), Nova("b8terceira", "xhigh").Tipico);

        // esforço sem nenhuma terminada: vale o que houver
        var outra = Nova("b9low", "low");
        Assert.Equal(5, outra.Amostras);

        // a revisão guarda o tempo dela: uma terminada no meio do caminho não faz o número voltar
        RevisaoAntiga("c1", 1000);
        var mesma = leitor.Ultima(ContaDoClaude, 7777, Notas, DateTime.Now)!;
        Assert.Equal("b9low", mesma.Id);
        Assert.Equal(outra.Tipico, mesma.Tipico);
    }

    /// <summary>
    /// O botão e a barra na aba: o botão manda o comando, e a barra aparece pelo que o Claude
    /// grava, também se o comando foi digitado direto. Rodando, ela mostra quanto andou, e o
    /// texto do botão é o status, legível mesmo sem aceitar clique; no fim fica cheia e verde.
    /// </summary>
    [AvaloniaFact]
    public async Task CodeReviewNaBarraDaAba()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var financeiro = vm.Selecionado!;
            await financeiro.IniciarCommand.ExecuteAsync(null);
            Assert.True(await Esperar(() => financeiro.Sessao is { Pid: not null }));
            var sessao = financeiro.Sessao!;
            Assert.True(await Esperar(() => Tela(sessao).Contains(">")), Tela(sessao));

            var botao = janela.FindControl<Button>("CodeReview")!;
            var barra = janela.FindControl<ProgressBar>("BarraDaRevisao")!;
            Dispatcher.UIThread.RunJobs();
            Assert.False(botao.IsEffectivelyEnabled); // o Claude ainda não avisou que subiu
            Assert.False(barra.IsVisible);
            Assert.Equal("Code review", financeiro.RotuloDaRevisao);

            sessao.Modelo.Send("echo pronto a> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => financeiro.RevisarCommand.CanExecute(null)));
            Dispatcher.UIThread.RunJobs();
            Assert.True(botao.IsEffectivelyEnabled);
            Assert.Equal(24, botao.Bounds.Height);
            Assert.Equal(EstadoDoTerminal.Ocioso, sessao.Estado);

            // o clique manda o comando
            await financeiro.RevisarCommand.ExecuteAsync(null);
            Assert.True(await Esperar(() => Tela(sessao).Contains("/code-review")), Tela(sessao));

            // o Claude começou a revisão em segundo plano, cinco minutos atrás; a anterior levou dez
            sessao.Modelo.Send("echo concluido b> \"%GTERM_ESTADO%\"\r"); // a conversa principal fica livre
            Assert.True(await Esperar(() => financeiro.RevisarCommand.CanExecute(null)));
            RevisaoAntiga("a8antiga", 10);
            var agentes = MontarRevisao(sessao.Pid!.Value, Financeiro, "22222222-3333-4444-5555-666666666666", "a9revisao");
            File.AppendAllText(Path.Combine(agentes, "agent-a9revisao.jsonl"), Passo(3));
            File.SetLastWriteTime(Path.Combine(agentes, "agent-a9revisao.forked-skill.json"), DateTime.Now.AddMinutes(-5));
            await LerRevisoes(vm);

            Assert.True(financeiro.RevisaoRodando);
            Assert.True(barra.IsVisible);
            Assert.False(barra.IsIndeterminate); // ela mostra quanto andou, não fica se movendo
            Assert.InRange(financeiro.PercentualDaRevisao, 49, 52);
            Assert.Equal(financeiro.PercentualDaRevisao, barra.Value);
            var preenchido = barra.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Indicator");
            Assert.Equal(barra.Bounds.Width * barra.Value / 100, preenchido.Bounds.Width, 0);
            Assert.False(botao.IsEffectivelyEnabled); // uma de cada vez
            Assert.False(financeiro.RevisarCommand.CanExecute(null));
            Assert.Equal($"Revisão ~{financeiro.PercentualDaRevisao}%", financeiro.RotuloDaRevisao);
            Assert.Contains("há 5 min", financeiro.DicaDaRevisao);
            Assert.Contains("3 passos", financeiro.DicaDaRevisao);
            Assert.Contains("estimativa", financeiro.DicaDaRevisao); // o número não finge ser exato
            Assert.Contains("10 min da revisão anterior", financeiro.DicaDaRevisao);
            Assert.Equal(1, botao.Opacity); // desabilitado, mas é onde está o status
            Assert.Contains("revisando", botao.Classes);
            Assert.Contains(botao.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith("Revisão ~") == true);

            // na largura da barra da aba, sem mexer na altura dela nem no terminal embaixo
            var faixa = janela.FindControl<Border>("BarraDaAba")!;
            Assert.True(barra.Bounds.Width > 500, "largura " + barra.Bounds.Width);
            Assert.Equal(janela.FindControl<Grid>("LinhaDaPesquisa")!.Bounds.Height, faixa.Bounds.Height);
            Assert.Equal(4, barra.Bounds.Height);
            Foto(janela, "revisao-rodando.png");

            // o Compactar não depende da revisão: a conversa principal segue livre
            Assert.True(financeiro.CompactarCommand.CanExecute(null));

            // terminou: cheia, verde, e o botão volta para revisar de novo
            File.WriteAllText(Path.Combine(agentes, "agent-a9revisao.meta.json"), """{ "finished": true }""");
            await LerRevisoes(vm);
            Assert.True(financeiro.RevisaoConcluida);
            Assert.True(barra.IsVisible);
            Assert.Equal(barra.Bounds.Width, preenchido.Bounds.Width, 0);
            Assert.Equal(100, barra.Value);
            Assert.Contains("concluida", barra.Classes);
            Assert.StartsWith("Revisado · ", financeiro.RotuloDaRevisao);
            Assert.Contains(botao.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith("Revisado · ") == true);
            Assert.True(financeiro.RevisarCommand.CanExecute(null));
            Assert.True(botao.IsEffectivelyEnabled);
            Assert.True(await Esperar(() => financeiro.TemRevisaoAnterior)); // a marca do projeto, na hora
            Foto(janela, "revisao-concluida.png");

            // interrompida: fica vermelha
            File.WriteAllText(Path.Combine(agentes, "agent-a9revisao.meta.json"), "{ }");
            File.WriteAllText(Path.Combine(ContaDoClaude, "projects", SessoesDoClaude.Chave(Financeiro), "22222222-3333-4444-5555-666666666666.jsonl"),
                """{"content":"a9revisao.output</output-file>\n<status>killed</status>"}""" + "\n");
            await LerRevisoes(vm);
            Assert.True(financeiro.RevisaoParada);
            Assert.Contains("parada", barra.Classes);
            Assert.Equal("Revisão parada", financeiro.RotuloDaRevisao);

            // outra aba tem a própria revisão: trocar de aba troca a barra
            var notas = Projeto(vm, "Notas");
            await notas.IniciarCommand.ExecuteAsync(null);
            Assert.True(await Esperar(() => notas.Sessao is { Pid: not null }));
            await LerRevisoes(vm);
            Assert.False(barra.IsVisible);
            financeiro.MostrarCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(barra.IsVisible);

            // encerrado o Claude, a revisão sai junto
            vm.PrazoDaSaida = TimeSpan.FromMilliseconds(100);
            sessao.Modelo.Send("exit\r");
            Assert.True(await Esperar(() => sessao.Encerrada));
            await financeiro.EncerrarCommand.ExecuteAsync(null);
            Assert.Null(financeiro.Revisao);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// O botão Compactar só vale com o Claude parado, o que só os hooks dizem: esmaecido na
    /// subida, enquanto ele trabalha e até o aviso do fim da compactação. O que estava escrito
    /// na entrada sai antes do comando, e o clique não interrompe nada que não devia.
    /// </summary>
    [AvaloniaFact]
    public async Task CompactarSoComOClaudeParado()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var financeiro = vm.Selecionado!;
            await financeiro.IniciarCommand.ExecuteAsync(null);
            Assert.True(await Esperar(() => financeiro.Sessao is { Pid: not null }));
            var sessao = financeiro.Sessao!;
            Assert.True(await Esperar(() => Tela(sessao).Contains(">")), Tela(sessao));

            var botao = janela.GetVisualDescendants().OfType<Button>()
                .Single(b => b.IsEffectivelyVisible && ReferenceEquals(b.Command, financeiro.CompactarCommand));
            Assert.Equal(24, botao.Bounds.Height);

            // sem o aviso de que o Claude subiu, nada: o Ctrl+C no meio da subida o derrubaria
            Dispatcher.UIThread.RunJobs();
            Assert.False(botao.IsEffectivelyEnabled);
            Foto(janela, "compactar-esperando.png");

            // parado: o que o hook faria, gravado pelo próprio shell
            sessao.Modelo.Send("echo pronto a> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => financeiro.CompactarCommand.CanExecute(null)), "ficou em " + sessao.Estado);
            Dispatcher.UIThread.RunJobs();
            Assert.True(botao.IsEffectivelyEnabled);
            Foto(janela, "compactar.png");

            // trabalhando, e parado de novo no fim da resposta
            sessao.Modelo.Send("echo rodando b> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => !financeiro.CompactarCommand.CanExecute(null)));
            sessao.Modelo.Send("echo concluido c> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => financeiro.CompactarCommand.CanExecute(null)));

            // perguntando: o Ctrl+C responderia à pergunta
            sessao.Modelo.Send("echo aguardando d> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => !financeiro.CompactarCommand.CanExecute(null)));
            sessao.Modelo.Send("echo concluido e> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => financeiro.CompactarCommand.CanExecute(null)));

            // o clique: o rascunho sai, o comando entra com Enter, e o botão espera o aviso
            sessao.Modelo.Send("rascunho");
            Assert.True(await Esperar(() => Tela(sessao).Contains("rascunho")), Tela(sessao));
            var clique = financeiro.CompactarCommand.ExecuteAsync(null);
            Assert.False(financeiro.Sessao!.EsperaComando);
            Assert.False(financeiro.CompactarCommand.CanExecute(null));
            await clique;
            Assert.True(await Esperar(() => Tela(sessao).Contains("/compact")), Tela(sessao));
            Assert.DoesNotContain("rascunho/compact", Tela(sessao));

            await Task.Delay(1200); // mais de um tique: sem o aviso, continua esperando
            Assert.False(financeiro.CompactarCommand.CanExecute(null));
            Assert.Equal(EstadoDoTerminal.Rodando, sessao.Estado);

            // o SessionStart do fim da compactação libera
            sessao.Modelo.Send("echo pronto f> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => financeiro.CompactarCommand.CanExecute(null)));
            Assert.Equal(EstadoDoTerminal.Ocioso, sessao.Estado);

            // encerrado, não há o que compactar
            sessao.Modelo.Send("exit\r");
            Assert.True(await Esperar(() => sessao.Encerrada));
            Assert.False(financeiro.CompactarCommand.CanExecute(null));
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// Com a Sessão (5h) do plano em 86% ou mais, o Claude que trabalha é interrompido e recebe o
    /// pedido de salvar a memória e parar, uma vez em cada janela de 5 horas. O parado, o abaixo
    /// do limite e a resposta guardada de uma janela que já zerou não mexem em nada.
    /// </summary>
    [AvaloniaFact]
    public async Task ClaudePausadoNoLimiteDaSessao()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var inicio = DateTime.Today.AddHours(12);
            var agora = inicio;
            vm.Relogio = () => agora;

            var uso = "85.9";
            var falhar = false;
            var consultas = 0;
            Transcript.Login(ContaDoClaude, agora.AddDays(1));
            vm.LimitesDoPlano = new LimitesDoPlano(_ =>
            {
                consultas++;
                return Task.FromResult(falhar
                    ? new LimitesDoPlano.Resposta(429, "")
                    : new LimitesDoPlano.Resposta(200, Transcript.Limites(agora).Replace("64.0", uso)));
            }, Path.Combine(_raiz, "claude-stats"));

            // o relógio da janela também confere: espera a conferência dele sair
            async Task Conferir()
            {
                Assert.True(await Esperar(() => !vm.VendoLimite));
                await vm.PausarNoLimiteAsync();
                Assert.True(await Esperar(() => !vm.VendoLimite));
            }

            var financeiro = vm.Selecionado!;
            await financeiro.IniciarCommand.ExecuteAsync(null);
            Assert.True(await Esperar(() => financeiro.Sessao is { Pid: not null }));
            var sessao = financeiro.Sessao!;
            Assert.True(await Esperar(() => Tela(sessao).Contains(">")), Tela(sessao));
            int Pedidos() => Tela(sessao).Replace("\n", "").Split("chegou a 86%").Length - 1;

            // parado no prompt não gasta: nem a conta é lida
            sessao.Modelo.Send("echo pronto a> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => sessao.EsperaComando), "ficou em " + sessao.Estado);
            await Conferir();
            Assert.Equal(0, consultas);

            // trabalhando, abaixo do limite
            sessao.Modelo.Send("echo rodando b> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => sessao.Estado == EstadoDoTerminal.Rodando));
            await Conferir();
            Assert.Equal(1, consultas);
            Assert.Null(sessao.PausadaNoLimite);

            // no limite: interrompido, com o pedido digitado
            agora = inicio.AddMinutes(3);
            uso = "86.0";
            await Conferir();
            Assert.Equal(2, consultas);
            Assert.Equal(agora, sessao.PausadaNoLimite);
            Assert.True(await Esperar(() => Pedidos() == 1), Tela(sessao));

            // continuar depois disso é com o usuário: na mesma janela, não interrompe de novo
            agora = inicio.AddMinutes(10);
            uso = "95.0";
            await Conferir();
            Assert.Equal(3, consultas);
            await Task.Delay(700);
            Assert.Equal(1, Pedidos());

            // a conta não respondeu e a resposta guardada é da janela que já zerou: nada
            agora = inicio.AddHours(4);
            falhar = true;
            await Conferir();
            Assert.Equal(4, consultas);
            Assert.Equal(inicio.AddMinutes(3), sessao.PausadaNoLimite);

            // na janela seguinte, de novo
            sessao.Modelo.Send("cls\r");
            Assert.True(await Esperar(() => Pedidos() == 0), Tela(sessao));
            agora = inicio.AddHours(4).AddMinutes(6);
            falhar = false;
            await Conferir();
            Assert.Equal(5, consultas);
            Assert.Equal(agora, sessao.PausadaNoLimite);
            Assert.True(await Esperar(() => Pedidos() == 1), Tela(sessao));
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// Com horário limite, o Claude aberto antes dele o recebe no prompt de sistema, e o que
    /// trabalha quando ele chega é interrompido com o pedido de salvar a memória e parar. Só na
    /// passagem: o que trabalha depois dele, e o Claude aberto depois, ficam como estão.
    /// </summary>
    [AvaloniaFact]
    public async Task ClaudePausadoNoHorarioLimite()
    {
        Assert.Equal(new TimeOnly(9, 30), MainViewModel.Horario(" 9:30 "));
        Assert.Null(MainViewModel.Horario("25:00"));
        Assert.Null(MainViewModel.Horario("17h45"));
        Assert.Null(MainViewModel.Horario(""));

        var ws = Montar();
        ws.HorarioLimite = "17:45";
        WorkspaceStore.Save(ws);
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var hoje = DateTime.Today;
            var agora = hoje.AddHours(17).AddMinutes(40);
            vm.Relogio = () => agora;
            static string Linha(TerminalSessao s) => Tela(s).Replace("\n", "");

            // aberto antes do horário: o eco no lugar do Claude mostra a instrução
            var financeiro = Projeto(vm, "Financeiro");
            await financeiro.IniciarCommand.ExecuteAsync(null);
            Assert.True(await Esperar(() => financeiro.Sessao is { Pid: not null }));
            var sessao = financeiro.Sessao!;
            Assert.True(await Esperar(() => Linha(sessao).Contains("17:45, hora local")), Tela(sessao));
            Assert.Contains("--append-system-prompt", Linha(sessao));
            int Pedidos() => Linha(sessao).Split("limite (17:45)").Length - 1;

            // trabalhando antes do horário
            sessao.Modelo.Send("echo rodando b> \"%GTERM_ESTADO%\"\r");
            Assert.True(await Esperar(() => sessao.Estado == EstadoDoTerminal.Rodando));
            await vm.PausarNoHorarioAsync();
            await Task.Delay(700);
            Assert.Equal(0, Pedidos());

            // o horário chega com ele trabalhando: interrompido, com o pedido digitado
            agora = hoje.AddHours(17).AddMinutes(45);
            await vm.PausarNoHorarioAsync();
            Assert.True(await Esperar(() => Pedidos() == 1), Tela(sessao));

            // depois do horário, o Claude que sobe não recebe limite, e trabalhar é com o usuário
            agora = hoje.AddHours(17).AddMinutes(50);
            var notas = Projeto(vm, "Notas");
            await notas.IniciarCommand.ExecuteAsync(null);
            Assert.True(await Esperar(() => notas.Sessao is { Pid: not null }));
            Assert.True(await Esperar(() => Tela(notas.Sessao!).Contains(">")), Tela(notas.Sessao!));
            Assert.DoesNotContain("--append-system-prompt", Linha(notas.Sessao!));
            await vm.PausarNoHorarioAsync();
            await Task.Delay(700);
            Assert.Equal(1, Pedidos());

            // no dia seguinte, de novo
            sessao.Modelo.Send("cls\r");
            Assert.True(await Esperar(() => Pedidos() == 0), Tela(sessao));
            agora = hoje.AddDays(1).AddHours(17).AddMinutes(44);
            await vm.PausarNoHorarioAsync();
            agora = hoje.AddDays(1).AddHours(17).AddMinutes(46);
            await vm.PausarNoHorarioAsync();
            Assert.True(await Esperar(() => Pedidos() == 1), Tela(sessao));
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    private static Release ReleaseDe(string tag) => new()
    {
        Tag = tag,
        Url = "https://exemplo/" + tag,
        Arquivos = new() { new ReleaseAsset { Nome = $"GTerm-{tag}-standalone.exe", Url = "https://exemplo/" + tag + ".exe", Tamanho = 129 * 1024 * 1024 } },
    };

    /// <summary>
    /// Um clique no rodapé resolve: procura e, com versão nova, já pergunta. Eram dois, e o
    /// segundo se perdia enquanto o primeiro procurava. Procura sempre, para não instalar a
    /// versão vista ao abrir se já saiu outra. Desistir deixa o convite, sem versão nova fica
    /// o ✓, e a falha aparece inteira na dica, porque no rodapé ela sai cortada.
    /// </summary>
    [AvaloniaFact]
    public async Task UmCliqueNoRodapeProcuraEPergunta()
    {
        Montar();
        var dialogos = new Dialogos();
        var vm = new MainViewModel(dialogos) { VersaoEmUso = "1.0.0.16" };
        var paginas = new List<string>();
        var consultas = 0;
        var release = ReleaseDe("1.0.0.17");
        vm.ProcurarRelease = () =>
        {
            consultas++;
            return Task.FromResult<Release?>(release);
        };
        vm.PodeTrocar = _ => true;
        vm.AbrirPagina = paginas.Add;

        // sem versão nova conhecida: o mesmo clique procura e pergunta
        Assert.False(vm.TemAtualizacao);
        await vm.AtualizacaoCommand.ExecuteAsync(null);
        Assert.Equal(1, consultas);
        Assert.Equal(1, dialogos.Perguntas);
        Assert.Contains("1.0.0.17 (129 MB)", dialogos.Pergunta);

        // desistiu: o convite continua, e a dica diz o que o clique faz
        Assert.Equal("Atualizar para 1.0.0.17", vm.Rodape);
        Assert.True(vm.TemAtualizacao);
        Assert.Contains("versão 1.0.0.17", vm.DicaDoRodape);

        // saiu outra enquanto o convite estava lá: o clique procura de novo e oferece a nova
        release = ReleaseDe("1.0.0.18");
        await vm.AtualizacaoCommand.ExecuteAsync(null);
        Assert.Equal(2, consultas);
        Assert.Equal(2, dialogos.Perguntas);
        Assert.Contains("1.0.0.18", dialogos.Pergunta);
        Assert.Equal("Atualizar para 1.0.0.18", vm.Rodape);

        // o convite que sobrou da consulta ao abrir: mesma versão, e o texto volta depois de procurar
        await vm.AtualizacaoCommand.ExecuteAsync(null);
        Assert.Equal("Atualizar para 1.0.0.18", vm.Rodape);

        // build de pasta não troca sozinho: o clique abre a página
        vm.PodeTrocar = _ => false;
        await vm.AtualizacaoCommand.ExecuteAsync(null);
        Assert.Equal(new[] { "https://exemplo/1.0.0.18" }, paginas);
        Assert.Equal(3, dialogos.Perguntas);

        // sem versão nova, nem pergunta nem convite: a release sumiu, ou já está nela. A pílula do
        // rodapé some, e o Sobre das configurações diz que está em dia
        vm.VersaoEmUso = "1.0.0.18";
        await vm.AtualizacaoCommand.ExecuteAsync(null);
        Assert.False(vm.TemAtualizacao);
        Assert.Equal("", vm.Rodape);
        Assert.False(vm.RodapeAVista);
        Assert.Equal("Em dia: é a versão mais nova", vm.SituacaoDaVersao);
        Assert.Equal("Procurar atualização", vm.DicaDoRodape);
        Assert.Equal(3, dialogos.Perguntas);

        // falhou: o rodapé corta, a dica tem a frase inteira, e não fica procurando para sempre
        vm.ProcurarRelease = () => throw new InvalidOperationException("sem rede nesta máquina");
        await vm.AtualizacaoCommand.ExecuteAsync(null);
        Assert.Equal("Não foi possível procurar: sem rede nesta máquina", vm.Rodape);
        Assert.True(vm.RodapeAVista);
        Assert.Equal(vm.Rodape, vm.DicaDoRodape);
        Assert.True(vm.AtualizacaoCommand.CanExecute(null));

        // build local não tem versão para comparar, e não consulta nada
        vm.VersaoEmUso = "";
        consultas = 0;
        await vm.AtualizacaoCommand.ExecuteAsync(null);
        Assert.StartsWith("Build local", vm.SituacaoDaVersao);
        Assert.Equal(0, consultas);
    }

    /// <summary>
    /// O botão do Sobre só procura: diz o que achou e, com versão nova, o convite aparece no pé
    /// da árvore e o botão passa a ser o de atualizar. Nunca pergunta nada por conta própria.
    /// </summary>
    [AvaloniaFact]
    public async Task OSobreProcuraEDizOQueAchou()
    {
        Montar();
        var dialogos = new Dialogos();
        var vm = new MainViewModel(dialogos) { VersaoEmUso = "1.0.0.16" };
        var release = ReleaseDe("1.0.0.16");
        vm.ProcurarRelease = () => Task.FromResult<Release?>(release);

        Assert.Equal("GTerm 1.0.0.16", vm.Versao);
        Assert.False(vm.RodapeAVista);
        Assert.Equal("Procurar atualização", vm.RotuloDeAtualizar);

        await vm.ProcurarAtualizacaoCommand.ExecuteAsync(null);
        Assert.Equal("Em dia: é a versão mais nova", vm.SituacaoDaVersao);
        Assert.False(vm.RodapeAVista);

        release = ReleaseDe("1.0.0.17");
        await vm.ProcurarAtualizacaoCommand.ExecuteAsync(null);
        Assert.Equal("Versão nova: 1.0.0.17", vm.SituacaoDaVersao);
        Assert.True(vm.RodapeAVista);
        Assert.Equal("Atualizar para 1.0.0.17", vm.Rodape);
        Assert.Equal("Atualizar para 1.0.0.17", vm.RotuloDeAtualizar);
        Assert.Equal(0, dialogos.Perguntas);

        vm.ProcurarRelease = () => throw new InvalidOperationException("sem rede");
        await vm.ProcurarAtualizacaoCommand.ExecuteAsync(null);
        Assert.Equal("Não foi possível procurar: sem rede", vm.SituacaoDaVersao);

        vm.VersaoEmUso = "";
        Assert.Equal("GTerm (build local)", vm.Versao);
    }

    /// <summary>
    /// A faixa das abas é a barra de título da janela: a área do app sobe até ela, com a altura
    /// dela. O que é botão recebe o clique; todo o resto é o fundo que o Windows trata como barra
    /// (arrasta, maximiza no duplo clique). No canto direito fica o lugar dos botões da janela.
    /// Arrastar de verdade só se confere no app aberto: aqui fica o que o sustenta.
    /// </summary>
    [AvaloniaFact]
    public async Task AFaixaDasAbasEABarraDeTitulo()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var financeiro = vm.Selecionado!;
            await financeiro.IniciarCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            // a área do app vai até a barra, na altura da faixa: a faixa da pesquisa começa logo embaixo
            Assert.True(janela.ExtendClientAreaToDecorationsHint);
            var filtro = janela.FindControl<Grid>("LinhaDaPesquisa")!;
            Assert.Equal(janela.ExtendClientAreaTitleBarHeightHint, filtro.TranslatePoint(default, janela)!.Value.Y);

            // o fundo dela, de ponta a ponta, é barra de título para o Windows
            var fundo = janela.FindControl<Border>("FundoDaBarra")!;
            Assert.Equal(Win32Properties.Win32HitTestValue.Caption, Win32Properties.GetNonClientHitTestResult(fundo));
            Assert.Equal(new Rect(0, 0, janela.Bounds.Width, 40), fundo.Bounds);

            Point Meio(Control c, double dx = 0) =>
                c.TranslatePoint(new Point(dx == 0 ? c.Bounds.Width / 2 : dx, c.Bounds.Height / 2), janela)!.Value;
            Button? BotaoEm(Point p) => (janela.InputHitTest(p) as Visual)?.FindAncestorOfType<Button>(includeSelf: true);

            var sessoes = janela.GetVisualDescendants().OfType<Button>().Single(b => b.Command == vm.VerSessoesCommand);
            var aba = janela.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("aba"));
            var consumo = janela.FindControl<Button>("BotaoDoConsumo")!;

            // os botões da faixa recebem o clique. A aba acabou de entrar, e na esteira o meio dela
            // às vezes ainda não recebia (3 de 4 execuções, em 13 e 16/11/2026; aqui, nunca): espera,
            // e se não vier diz o que estava no lugar
            string NoMeio(Control c)
            {
                var p = Meio(c);
                var v = janela.InputHitTest(p) as Control;
                return $"{v?.GetType().Name} \"{v?.Name}\" em {p}; aba {c.Bounds}, rolagem {c.FindAncestorOfType<ScrollViewer>()?.Bounds}, " +
                       $"faixa {janela.FindControl<Grid>("FaixaDasAbas")!.Bounds}, janela {janela.Bounds}";
            }
            Assert.Same(sessoes, BotaoEm(Meio(sessoes)));
            var antes = NoMeio(aba);
            Assert.True(await Esperar(() => BotaoEm(Meio(aba)) == aba), $"antes: {antes} | depois: {NoMeio(aba)}");
            Assert.Same(consumo, BotaoEm(Meio(consumo)));
            var agentes = janela.FindControl<Button>("BotaoDosAgentes")!;
            Assert.Same(agentes, BotaoEm(Meio(agentes)));

            // os vãos são o fundo: ao lado de Sessões, depois da última aba (a rolagem das abas não
            // tem fundo que tape) e o vão que sempre sobra antes das pílulas do canto
            Assert.Same(fundo, janela.InputHitTest(Meio(sessoes, sessoes.Bounds.Width + 10)));
            Assert.Same(fundo, janela.InputHitTest(Meio(aba, aba.Bounds.Width + 40)));
            Assert.Same(fundo, janela.InputHitTest(Meio(consumo, -18)));
            Assert.Same(fundo, janela.InputHitTest(new Point(600, 3)));  // em cima das pílulas
            Assert.Same(fundo, janela.InputHitTest(new Point(600, 37))); // e embaixo delas
            Assert.NotSame(fundo, janela.InputHitTest(new Point(600, 44))); // fora da faixa já é o app

            // sem barra para ocupar (aqui, sem tela), as pílulas vão até a beirada; na barra, param
            // antes dos três botões da janela, de 45 cada um
            var faixa = janela.FindControl<Grid>("FaixaDasAbas")!;
            var terminal = janela.GetVisualDescendants().OfType<Button>().Single(b => b.Command == vm.AlternarAuxiliarCommand);
            double Direita(Control c) => c.TranslatePoint(new Point(c.Bounds.Width, 0), janela)!.Value.X;
            Assert.False(janela.IsExtendedIntoWindowDecorations);
            Assert.Equal(janela.Bounds.Width - 10, Direita(terminal));
            faixa.Classes.Set("naBarra", true);
            Dispatcher.UIThread.RunJobs();
            Assert.True(Direita(terminal) <= janela.Bounds.Width - 3 * 45, "a pílula ficou por baixo dos botões da janela");
            faixa.Classes.Set("naBarra", false);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    // a janela também lê sozinha (ao trocar de projeto, a cada 5 s): espera essa sair e lê de novo
    private static async Task LerConsumo(MainViewModel vm)
    {
        Assert.True(await Esperar(() => !vm.LendoConsumo));
        await vm.LerConsumoAsync();
        Assert.True(await Esperar(() => !vm.LendoConsumo));
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// O cartão do consumo ao lado do terminal, no lugar do painel lateral do cia: a pílula do canto
    /// o abre e fecha e a escolha fica gravada. Com o projeto parado mostra a última conversa dele;
    /// com o Claude aberto, a conversa da aba. Os limites do plano vêm de uma conta de mentira.
    /// </summary>
    [AvaloniaFact]
    public async Task CartaoDoConsumoAoLadoDoTerminal()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var agora = DateTime.Today.AddHours(12);
            vm.Relogio = () => agora;

            var consultas = 0;
            Transcript.Login(ContaDoClaude, agora.AddHours(1));
            vm.LimitesDoPlano = new LimitesDoPlano(_ =>
            {
                consultas++;
                return Task.FromResult(new LimitesDoPlano.Resposta(200, Transcript.Limites(agora)));
            }, Path.Combine(_raiz, "claude-stats"));

            // uma conversa de ontem no Financeiro
            var conversas = Path.Combine(ContaDoClaude, "projects", SessoesDoClaude.Chave(Financeiro));
            Directory.CreateDirectory(conversas);
            File.WriteAllText(Path.Combine(conversas, "antiga.jsonl"),
                Transcript.Resposta("msg_a", agora.AddDays(-1), 100, 900, 4000, 5000) + "\n");
            File.SetLastWriteTime(Path.Combine(conversas, "antiga.jsonl"), agora.AddDays(-1));

            var cartao = janela.FindControl<Border>("CartaoDoConsumo")!;
            var botao = janela.FindControl<Button>("BotaoDoConsumo")!;
            List<string?> Textos() => cartao.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            ProgressBar Medidor(int i) => cartao.GetVisualDescendants().OfType<ProgressBar>().Where(b => b.IsEffectivelyVisible).ElementAt(i);

            // fechado até pedir: nada é lido, nem a conta consultada
            Assert.False(cartao.IsVisible);
            Assert.False(vm.ConsumoVisivel);
            Assert.DoesNotContain("destacado", botao.Classes);
            Assert.Equal(24, botao.Bounds.Height);
            await vm.LerConsumoAsync();
            Assert.Equal(0, consultas);

            // aberto com o projeto parado: a última conversa dele, os limites e os dias
            var financeiro = vm.Selecionado!;
            vm.AlternarConsumoCommand.Execute(null);
            await LerConsumo(vm);
            Assert.True(cartao.IsVisible);
            Assert.Contains("destacado", botao.Classes);
            Assert.True(WorkspaceStore.Load().Consumo);
            Assert.Equal(1, consultas);

            var textos = Textos();
            foreach (var texto in new[]
                     {
                         "Consumo", "Max",
                         "CONTEXTO", "5%", "9,1 mil de 200 mil tokens",
                         "LIMITES DO PLANO", "Sessão (5h)", "64%", "zera em 3h12", "Semana (7d)", "23%", "Semana Sonnet", "82%", "limite semanal",
                         "ÚLTIMA SESSÃO", "10 mil", "entrada", "100", "1%", "saída", "900", "9%", "cache gravado", "4 mil", "40%",
                         "cache lido", "5 mil", "50%", "cache 55% · 10 mil por resposta",
                         "PROJETO · 14 DIAS", "hoje",
                     })
                Assert.Contains(texto, textos);
            Assert.DoesNotContain(vm.Consumo.AvisoDoContexto, textos);
            Assert.DoesNotContain("lendo…", textos);
            Assert.Equal(new long[] { 10_000, 0 }, vm.Consumo.PorDia.Skip(12));

            // os medidores: o contexto e a sessão em verde, a semana do Sonnet em vermelho
            Assert.Equal(4, cartao.GetVisualDescendants().OfType<ProgressBar>().Count(b => b.IsEffectivelyVisible));
            Assert.DoesNotContain("alerta", Medidor(0).Classes);
            Assert.Contains("alerta", Medidor(1).Classes);   // 64% da sessão: da metade em diante
            Assert.DoesNotContain("critico", Medidor(2).Classes);
            Assert.Contains("critico", Medidor(3).Classes);
            Assert.Equal(6, Medidor(0).Bounds.Height);
            Assert.Equal(64, Medidor(1).Value);
            var barra = cartao.GetVisualDescendants().OfType<BarraEmpilhada>().Single();
            Assert.Equal(new double[] { 100, 900, 4000, 5000 }, barra.Partes);
            Assert.True(barra.Bounds.Width > 200, "largura " + barra.Bounds.Width);
            var dias = cartao.GetVisualDescendants().OfType<BarrasPorDia>().Single();
            Assert.Equal(14, dias.Valores!.Count);
            Assert.Equal(14, dias.Rotulos!.Count);
            Assert.True(dias.IsEffectivelyVisible);
            Foto(janela, "consumo-parado.png");

            // o Claude sobe, e a conversa da aba é a que ele diz estar: outra, de hoje, com o
            // contexto acima do que o cia retoma sozinho
            await financeiro.IniciarCommand.ExecuteAsync(null);
            Assert.True(await Esperar(() => financeiro.Sessao is { Pid: not null }));
            var pid = financeiro.Sessao!.Pid!.Value;
            await LerConsumo(vm);
            Assert.Contains("SESSÃO", Textos());
            Assert.Contains("O Claude ainda não respondeu nesta conversa.", Textos());
            Assert.DoesNotContain("CONTEXTO", Textos());

            Directory.CreateDirectory(Path.Combine(ContaDoClaude, "sessions"));
            File.WriteAllText(Path.Combine(ContaDoClaude, "sessions", pid + ".json"),
                $$"""{"pid":{{pid}},"sessionId":"nova","cwd":{{Json(Financeiro)}}}""");
            File.WriteAllText(Path.Combine(conversas, "nova.jsonl"),
                Transcript.Pergunta + "\n" + Transcript.Resposta("msg_b", agora.AddMinutes(-10), 2, 1000, 10_000, 150_000) + "\n");
            agora = agora.AddSeconds(90); // os dias do projeto são relidos a cada minuto
            await LerConsumo(vm);

            textos = Textos();
            foreach (var texto in new[]
                     {
                         "CONTEXTO", "80%", "160 mil de 200 mil tokens", vm.Consumo.AvisoDoContexto,
                         "SESSÃO", "161 mil", "cache 94% · 161 mil por resposta", "PROJETO · 14 DIAS", "171 mil",
                     })
                Assert.Contains(texto, textos);
            Assert.DoesNotContain("ÚLTIMA SESSÃO", textos);
            Assert.Contains("critico", Medidor(0).Classes);
            Assert.Equal(new long[] { 10_000, 161_002 }, vm.Consumo.PorDia.Skip(12));
            Assert.Equal(1, consultas); // a conta não é consultada a cada volta: a resposta vale 2 minutos
            Assert.True(vm.AbaAtiva is not null && cartao.Bounds.Height > 400, "altura " + cartao.Bounds.Height);

            // com o cartão aberto na janela padrão, os botões do cabeçalho do terminal não cabem com
            // o nome: ficam só com o ícone, todos à vista, em vez de sumir pela direita
            var botoes = janela.FindControl<StackPanel>("BotoesDaAba")!;
            var nome = botoes.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Retomar");
            Assert.Contains("apertada", botoes.Classes);
            Assert.False(nome.IsVisible);
            Assert.All(botoes.Children.Where(c => c.IsVisible),
                c => Assert.True(c.Bounds.Right <= botoes.Bounds.Width + 0.5, $"{c.Bounds.Right} em {botoes.Bounds.Width}"));
            Assert.All(botoes.Children.OfType<Button>().Where(b => b.IsVisible), b => Assert.Equal(24, b.Bounds.Height));
            Foto(janela, "consumo.png");

            // fechado o cartão, há lugar de novo e os nomes voltam; aberto, somem outra vez
            vm.AlternarConsumoCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain("apertada", botoes.Classes);
            Assert.True(nome.IsVisible);
            vm.AlternarConsumoCommand.Execute(null);
            await LerConsumo(vm);
            Assert.Contains("apertada", botoes.Classes);

            // outro projeto à vista: o cartão é dele, e sem conversa diz isso
            vm.Ver(Projeto(vm, "Notas"));
            await LerConsumo(vm);
            textos = Textos();
            Assert.Contains("Nenhuma conversa neste projeto.", textos);
            Assert.DoesNotContain("161 mil", textos);
            Assert.Contains("64%", textos); // os limites são da conta: continuam
            Assert.Equal(1, consultas);

            // vencida a resposta da conta, a volta seguinte consulta de novo
            agora = agora.AddMinutes(2);
            await LerConsumo(vm);
            Assert.Equal(2, consultas);

            // fechado, some e fica gravado
            vm.AlternarConsumoCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(cartao.IsVisible);
            Assert.DoesNotContain("destacado", botao.Classes);
            Assert.False(WorkspaceStore.Load().Consumo);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    // a janela também lê sozinha (a cada 2 s, ao trocar de projeto): espera essa sair e lê de novo
    private static async Task LerAgentes(MainViewModel vm)
    {
        Assert.True(await Esperar(() => !vm.LendoAgentes));
        await vm.LerAgentesAsync(forcar: true);
        Assert.True(await Esperar(() => !vm.LendoAgentes));
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// O cartão dos agentes ao lado do terminal (nota do GNotas, 18/12/2026): a pílula do canto o abre
    /// e fecha e a escolha fica gravada. Com o projeto parado mostra os agentes da última conversa;
    /// com o Claude aberto, os da conversa da aba, na ordem, com o tipo na cor e o estado no anel. O
    /// agente que roda tem o fio animado, e a linha dele continua a mesma quando ele termina.
    /// </summary>
    [AvaloniaFact]
    public async Task CartaoDosAgentesAoLadoDoTerminal()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var agora = DateTime.Now;

            static string Iso(DateTime d) => d.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
            static string Pedido(DateTime q) =>
                "{\"parentUuid\":null,\"isSidechain\":true,\"type\":\"user\",\"message\":{\"role\":\"user\",\"content\":\"faça\"},\"timestamp\":\"" + Iso(q) + "\"}";
            static string Ferramenta(DateTime q, string nome) =>
                "{\"parentUuid\":\"p\",\"isSidechain\":true,\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"tool_use\",\"name\":\"" + nome +
                "\",\"input\":{}}]},\"type\":\"assistant\",\"timestamp\":\"" + Iso(q) + "\"}";
            string Agente(string sessao, string id, string meta, params string[] linhas)
            {
                var dir = AgentesDoClaude.Pasta(ContaDoClaude, Financeiro, sessao);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, $"agent-{id}.jsonl"), string.Concat(linhas.Select(l => l + "\n")));
                File.WriteAllText(Path.Combine(dir, $"agent-{id}.meta.json"), meta);
                return Path.Combine(dir, $"agent-{id}.meta.json");
            }

            // a última conversa do Financeiro chamou um Explore, que terminou, e um auditor, parado no Ctrl+C
            var conversas = Path.Combine(ContaDoClaude, "projects", SessoesDoClaude.Chave(Financeiro));
            Directory.CreateDirectory(conversas);
            File.WriteAllText(Path.Combine(conversas, "antiga.jsonl"), Transcript.Pergunta + "\n");
            Agente("antiga", "auditor", """{"agentType":"auditor","isBuiltIn":false,"description":"Esteira: auditor","model":"claude-fable-5-2","stoppedByUser":true}""",
                Pedido(agora.AddMinutes(-30)));
            Agente("antiga", "explore", """{"agentType":"Explore","isBuiltIn":true,"description":"Procura os hooks","model":"claude-opus-5-5","finished":true}""",
                Pedido(agora.AddMinutes(-40)), Ferramenta(agora.AddMinutes(-39), "Grep"));
            // o fim é a última gravação do diário
            File.SetLastWriteTime(Path.Combine(AgentesDoClaude.Pasta(ContaDoClaude, Financeiro, "antiga"), "agent-explore.jsonl"),
                agora.AddMinutes(-39));

            var cartao = janela.FindControl<Border>("CartaoDosAgentes")!;
            var botao = janela.FindControl<Button>("BotaoDosAgentes")!;
            List<string?> Textos() => cartao.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            Border CartaoDo(int i) => cartao.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("agente")).ElementAt(i);
            Avalonia.Controls.Shapes.Ellipse Anel(int i) => CartaoDo(i).GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Single();
            Avalonia.Controls.Shapes.Ellipse AnelDoClaude() => cartao.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().First(e => e.DataContext is MainViewModel);
            Avalonia.Controls.Shapes.Line Fio(int i) => cartao.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Line>().ElementAt(i);
            TextBlock Tipo(string tipo) => cartao.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == tipo);

            // fechado até pedir: nada é lido
            Assert.False(cartao.IsVisible);
            Assert.False(vm.AgentesVisivel);
            Assert.DoesNotContain("destacado", botao.Classes);
            Assert.Equal(24, botao.Bounds.Height);
            await vm.LerAgentesAsync(forcar: true);
            Assert.Empty(vm.Agentes.Linhas);

            // aberto com o projeto parado: os da última conversa, na ordem em que começaram
            var financeiro = vm.Selecionado!;
            vm.AlternarAgentesCommand.Execute(null);
            await LerAgentes(vm);
            Assert.True(cartao.IsVisible);
            Assert.Contains("destacado", botao.Classes);
            Assert.True(WorkspaceStore.Load().Agentes);
            Assert.Equal(new[] { "explore", "auditor" }, vm.Agentes.Linhas.Select(l => l.Id));

            var textos = Textos();
            foreach (var texto in new[]
                     {
                         "Agentes", "2 agentes", "Claude", "última conversa",
                         "Explore", "opus-5-5", "Procura os hooks", "auditor", "fable-5-2", "Esteira: auditor",
                     })
                Assert.Contains(texto, textos);
            Assert.EndsWith(" · 1 min · 1 passo", vm.Agentes.Linhas[0].Andamento);
            Assert.Contains("concluido", Anel(0).Classes);
            Assert.DoesNotContain("concluido", Anel(1).Classes);
            Assert.DoesNotContain("rodando", Anel(1).Classes);
            Assert.Contains("azul", Tipo("Explore").Classes);
            Assert.Contains("amarelo", Tipo("auditor").Classes);
            Assert.DoesNotContain("rodando", Fio(0).Classes);
            // sem o Claude na aba, o nó dele não tem anel de estado
            Assert.False(AnelDoClaude().IsVisible);

            // o Claude sobe na aba: a conversa dele, que ainda não existe
            await financeiro.IniciarCommand.ExecuteAsync(null);
            Assert.True(await Esperar(() => financeiro.Sessao is { Pid: not null }));
            var pid = financeiro.Sessao!.Pid!.Value;
            await LerAgentes(vm);
            Assert.True(AnelDoClaude().IsVisible);
            Assert.Contains("conversa da aba", Textos());
            Assert.Contains("O Claude ainda não começou a conversa.", Textos());
            Assert.Empty(vm.Agentes.Linhas);

            // ela chama um Plan, que roda: o anel gira, o contorno acende e o fio anda
            Directory.CreateDirectory(Path.Combine(ContaDoClaude, "sessions"));
            File.WriteAllText(Path.Combine(ContaDoClaude, "sessions", pid + ".json"),
                $$"""{"pid":{{pid}},"sessionId":"nova","cwd":{{Json(Financeiro)}}}""");
            var meta = Agente("nova", "plan", """{"agentType":"Plan","isBuiltIn":true,"description":"Plano Fable: painel","model":"fable"}""",
                Pedido(agora.AddMinutes(-2)), Ferramenta(agora.AddMinutes(-1), "Read"));
            await LerAgentes(vm);
            var linha = Assert.Single(vm.Agentes.Linhas);
            Assert.True(linha.Rodando);
            Assert.EndsWith(" · 1 passo · Read", linha.Andamento);
            Assert.Contains("1 de 1 rodando", Textos());
            Assert.Contains("roxo", Tipo("Plan").Classes);
            Assert.Contains("rodando", Anel(0).Classes);
            Assert.Contains("rodando", CartaoDo(0).Classes);
            Assert.Contains("rodando", Fio(0).Classes);
            Assert.True(CartaoDo(0).Bounds.Width > 200, "largura " + CartaoDo(0).Bounds.Width);
            Foto(janela, "agentes.png");

            // terminou: a mesma linha, sem recomeçar a animação de ninguém, agora concluída
            File.WriteAllText(meta, """{"agentType":"Plan","isBuiltIn":true,"description":"Plano Fable: painel","model":"fable","finished":true}""");
            File.SetLastWriteTimeUtc(meta, DateTime.UtcNow.AddSeconds(5));
            await LerAgentes(vm);
            Assert.Same(linha, Assert.Single(vm.Agentes.Linhas));
            Assert.True(linha.Concluido);
            Assert.Contains("concluido", Anel(0).Classes);
            Assert.DoesNotContain("rodando", Fio(0).Classes);
            Assert.Contains("1 agente", Textos());

            // o Claude sai sozinho: a volta seguinte do relógio já mostra a última conversa, sem esperar o minuto
            financeiro.Sessao!.Modelo.Send("exit\r");
            Assert.True(await Esperar(() => financeiro.Sessao!.Encerrada));
            Assert.True(await Esperar(() => !vm.LendoAgentes));
            await vm.LerAgentesAsync();
            Assert.True(await Esperar(() => !vm.LendoAgentes));
            Assert.Contains("última conversa", Textos());
            Assert.Equal(new[] { "explore", "auditor" }, vm.Agentes.Linhas.Select(l => l.Id));

            // outro projeto à vista: o cartão é dele, e sem conversa diz isso
            vm.Ver(Projeto(vm, "Notas"));
            await LerAgentes(vm);
            Assert.Empty(vm.Agentes.Linhas);
            Assert.Contains("Nenhuma conversa neste projeto.", Textos());
            Assert.Contains("última conversa", Textos());

            // fechado, some e fica gravado
            vm.AlternarAgentesCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(cartao.IsVisible);
            Assert.DoesNotContain("destacado", botao.Classes);
            Assert.False(WorkspaceStore.Load().Agentes);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// O rodapé da árvore é o do GNotas: só a engrenagem das configurações, à esquerda e sem fundo;
    /// a versão fica no Sobre delas. Com versão nova, ao lado dela, a pílula verde do convite.
    /// Procurando, ela não aceita clique, mas continua na cor.
    /// </summary>
    [AvaloniaFact]
    public void BotaoDoRodapeNaJanela()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var engrenagem = janela.FindControl<Button>("BotaoDasConfiguracoes")!;
            var botao = janela.FindControl<Button>("BotaoDoRodape")!;
            string Texto() => Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(botao).OfType<TextBlock>().Last().Text!;
            Avalonia.Media.Color Cor(Avalonia.Media.IBrush? b) => ((Avalonia.Media.ISolidColorBrush)b!).Color;
            static Avalonia.Media.Color Hex(string h) => Avalonia.Media.Color.Parse(h);

            // sozinha, no canto esquerdo da árvore, sem a pílula da versão
            Assert.True(engrenagem.IsEffectivelyVisible);
            Assert.Equal(Glifos.Ajustes, Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(engrenagem).OfType<TextBlock>().Single().Text);
            Assert.True(engrenagem.TranslatePoint(default, janela)!.Value.X < 12);
            Assert.Equal(Avalonia.Media.Colors.Transparent, Cor(engrenagem.Background));
            Assert.False(botao.IsVisible);
            Foto(janela, "rodape.png");

            vm.AtualizacaoTag = "1.0.0.18";
            Dispatcher.UIThread.RunJobs();
            var fundo = botao.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
            Assert.True(botao.IsEffectivelyVisible);
            Assert.Contains("pilula", botao.Classes);
            Assert.Equal(Hex("#241F9D55"), Cor(fundo.Background));
            Assert.Equal(Glifos.Atualizar, Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(botao).OfType<TextBlock>().First().Text);
            Assert.Equal("Atualizar para 1.0.0.18", Texto());
            Assert.Equal(24, botao.Bounds.Height);
            Assert.True(botao.TranslatePoint(default, janela)!.Value.X > engrenagem.TranslatePoint(default, janela)!.Value.X);
            Foto(janela, "rodape-versao-nova.png");

            // procurando: desligado, mas na cor e com o andamento legível
            botao.IsEnabled = false;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Hex("#241F9D55"), Cor(fundo.Background));
            Assert.Equal(1, botao.Opacity);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// A dica dos botões do rodapé abre em cima deles, nunca por cima: no pé da tela, a do
    /// Avalonia (no ponteiro, 20 px abaixo) não cabe, vira para cima sem desfazer os 20 px e
    /// cobre o ponteiro. O clique ia para a dica, e a engrenagem "às vezes" não abria.
    /// </summary>
    [AvaloniaFact]
    public async Task DicaDoRodapeNaoCobreOBotao()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();

            // como a do usuário: a janela 4 px acima do pé da área de trabalho
            var area = janela.Screens.Primary!.WorkingArea;
            janela.Position = new PixelPoint(area.X + 100, area.Bottom - (int)janela.Bounds.Height - 4);
            vm.AtualizacaoTag = "1.0.0.18";
            Dispatcher.UIThread.RunJobs();

            // a dica que o Avalonia criou para o botão, e onde ela abriu na tela
            var daDica = (AvaloniaProperty)typeof(ToolTip).GetField("ToolTipProperty",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
            foreach (var nome in new[] { "BotaoDasConfiguracoes", "BotaoDoRodape" })
            {
                var botao = janela.FindControl<Button>(nome)!;
                var meio = botao.TranslatePoint(new Point(botao.Bounds.Width / 2, botao.Bounds.Height / 2), janela)!.Value;
                janela.MouseMove(meio);
                Assert.True(await Esperar(() => ToolTip.GetIsOpen(botao)), nome);

                var aberta = (ToolTip)botao.GetValue(daDica)!;
                var dica = new PixelRect(aberta.PointToScreen(default), PixelSize.FromSize(aberta.Bounds.Size, 1));
                var naTela = new PixelRect(botao.PointToScreen(default), PixelSize.FromSize(botao.Bounds.Size, 1));
                Assert.True(dica.Bottom <= naTela.Y && dica.Bottom >= naTela.Y - 10 && dica.X == naTela.X,
                    $"{nome}: dica em {dica}, botão em {naTela}");

                janela.MouseMove(new Point(meio.X, 100));
                Assert.True(await Esperar(() => !ToolTip.GetIsOpen(botao)), nome);
            }
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// A nota do projeto no caderno Projetos do GNotas: o quadro do projeto parado diz quantos
    /// itens faltam e qual é o primeiro. Com o que fazer, o ▶ abre o Claude na /gnotas, antes da
    /// regra do cia, e a sessão de hoje fica no Continuar; com tudo feito, abre como o cia, e a
    /// pílula Notas fica à parte. Projeto sem nota não tem a pílula. De quebra, a linha da árvore:
    /// a estrela e o ▶ são bolinhas do mesmo tamanho, e uma não encosta na outra.
    /// </summary>
    [AvaloniaFact]
    public async Task NotasDoGNotasNoQuadroENaAba()
    {
        var ws = Montar();
        var gnotas = Path.Combine(_raiz, "gnotas");
        Directory.CreateDirectory(Path.Combine(gnotas, GNotas.Caderno));
        File.WriteAllText(Path.Combine(gnotas, GNotas.Caderno, "financeiro.md"),
            "## Melhorias\r\n- Exportar o razão;\r\n  - ![](../anexos/ev1.png)\r\n- ✅ Filtro por conta;\r\n## Bugs\r\n- Total errado\r\n");
        File.WriteAllText(Path.Combine(gnotas, GNotas.Caderno, "GTerm.md"), "## Melhorias\r\n- ✅ Abas na barra;\r\n## Bugs\r\n");
        ws.PastaDoGNotas = gnotas;
        WorkspaceStore.Save(ws);

        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var financeiro = Projeto(vm, "Financeiro");
            Assert.Same(financeiro, vm.Selecionado);
            Assert.True(await Esperar(() => financeiro.TemNota && financeiro.GitLido));

            var quadro = Quadro(janela);
            Assert.Contains("2 a fazer no GNotas", quadro);
            Assert.Contains("Exportar o razão", quadro);
            Assert.Contains("1 feito", quadro);
            bool TemBotaoDeNotas(ProjetoViewModel p) =>
                janela.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && b.Command == p.NotasCommand);
            Assert.Contains("2 a fazer", financeiro.DicaDasNotas);

            // com o que fazer, o botão de abrir é o das Notas, e a pílula Notas não se repete ao lado
            // dele. A sessão de hoje, que o cia retomaria, fica no Continuar
            Assert.True(financeiro.AbreNasNotas);
            Assert.Equal("Abrir nas Notas", financeiro.RotuloDeAbrir);
            Assert.Contains("Abrir nas Notas", janela.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
            Assert.False(TemBotaoDeNotas(financeiro));
            Assert.Equal("2 a fazer no GNotas: abre na /gnotas.", financeiro.TextoDaSessao);
            Assert.True(await Esperar(() => financeiro.SessaoLida));
            var agora = DateTime.Now;
            vm.Relogio = () => agora;
            financeiro.UltimaSessao = new UltimaSessao("abc", agora, 40, "Razão por conta", 40_000);
            Assert.True(financeiro.Retomavel);
            Assert.True(financeiro.PodeContinuar);
            Assert.EndsWith("A sessão de hoje fica no Continuar a última.", financeiro.TextoDaSessao);
            Dispatcher.UIThread.RunJobs();
            Foto(janela, "quadro-notas.png");

            // a linha escolhida mostra a estrela e o ▶: duas bolinhas de 22, com respiro entre elas
            var linha = janela.GetVisualDescendants().OfType<Border>()
                .First(b => b.Classes.Contains("linha") && b.DataContext is LinhaDoProjeto l && l.Projeto == financeiro);
            var estrela = linha.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("estrela"));
            var play = linha.GetVisualDescendants().OfType<Button>().Single(b => b.Command == financeiro.IniciarCommand);
            Assert.Equal(new Size(22, 22), estrela.Bounds.Size);
            Assert.Equal(new Size(22, 22), play.Bounds.Size);
            double X(Visual v) => v.TranslatePoint(default, janela)!.Value.X;
            Assert.True(X(play) - (X(estrela) + estrela.Bounds.Width) >= 3, "a estrela encosta no ▶");
            Assert.True(linha.Bounds.Width - (X(play) - X(linha) + play.Bounds.Width) >= 4, "o ▶ encosta na beira da linha");

            // sem nota no GNotas, sem a pílula
            var notas = Projeto(vm, "Notas");
            vm.Selecionado = notas;
            Assert.True(await Esperar(() => notas.GitLido));
            Assert.False(notas.TemNota);
            Assert.False(TemBotaoDeNotas(notas));

            // com tudo feito, o ▶ abre como o cia (o /retomar, fora da BMSoft), e a pílula Notas
            // fica ao lado
            var gterm = Projeto(vm, "GTerm");
            vm.Selecionado = gterm;
            Assert.True(await Esperar(() => gterm.TemNota && gterm.GitLido));
            Assert.False(gterm.AbreNasNotas);
            Assert.True(gterm.NotasAParte);
            Assert.True(TemBotaoDeNotas(gterm));
            Assert.Equal("Abrir o Claude", gterm.RotuloDeAbrir);
            await gterm.IniciarCommand.ExecuteAsync(null);
            var doGTerm = gterm.Sessao!;
            doGTerm.Medir(160, 50);
            Assert.True(await Esperar(() => Tela(doGTerm).Contains("/retomar")), Tela(doGTerm));
            Assert.DoesNotContain("/gnotas", Tela(doGTerm));

            // o ▶ do que tem o que fazer abre o Claude na /gnotas, e o cia grava o modo no recente
            await financeiro.IniciarCommand.ExecuteAsync(null);
            var sessao = financeiro.Sessao!;
            sessao.Medir(160, 50);
            Assert.True(await Esperar(() => Tela(sessao).Contains("/gnotas")), Tela(sessao));
            Assert.Equal("gnotas", Cia.LerEstado(Estado)!.Recentes[0].Modo);

            // com a aba à frente, a pílula no cabeçalho do terminal
            Assert.True(await Esperar(() => janela.FindControl<Button>("NotasDaAba")!.IsEffectivelyVisible));
            Foto(janela, "aba-notas.png");
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// Encerrar a aba da frente traz a que ficou no lugar dela, com o teclado no terminal, sem
    /// precisar clicar em nada; a última dá lugar à anterior. Encerrar uma aba de trás não tira
    /// ninguém da frente, e sem outra aba fica o quadro do projeto.
    /// </summary>
    [AvaloniaFact]
    public async Task EncerrarAAbaDaFrenteTrazAProxima()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var financeiro = Projeto(vm, "Financeiro");
            var notas = Projeto(vm, "Notas");
            var gterm = Projeto(vm, "GTerm");

            async Task Abrir(ProjetoViewModel p)
            {
                await p.IniciarCommand.ExecuteAsync(null);
                Assert.True(await Esperar(() => p.Sessao is { Pid: not null }));
            }

            // o Claude já tinha saído: sem a pergunta de confirmação
            async Task Encerrar(ProjetoViewModel p)
            {
                p.Sessao!.Modelo.Send("exit\r");
                Assert.True(await Esperar(() => p.Sessao!.Encerrada));
                await p.EncerrarCommand.ExecuteAsync(null);
                Dispatcher.UIThread.RunJobs();
            }

            void NaFrente(ProjetoViewModel p)
            {
                Assert.Same(p, vm.Selecionado);
                Assert.Same(p, vm.AbaAtiva);
                Assert.True(p.AVista);
                Assert.False(vm.MostrarParado);
                var foco = Assert.IsType<TerminalControl>(janela.FocusManager!.GetFocusedElement());
                Assert.Same(p.Sessao!.Modelo, foco.Model);
            }

            await Abrir(financeiro);
            await Abrir(notas);
            await Abrir(gterm);
            Assert.Equal(new[] { financeiro, notas, gterm }, vm.Abertos);

            // a do meio: vem a que estava à direita, e ela fica no lugar da que saiu
            vm.Ver(notas);
            Dispatcher.UIThread.RunJobs();
            await Encerrar(notas);
            Assert.Equal(new[] { financeiro, gterm }, vm.Abertos);
            NaFrente(gterm);

            // a última da fila: vem a anterior
            await Encerrar(gterm);
            Assert.Equal(new[] { financeiro }, vm.Abertos);
            NaFrente(financeiro);

            // uma aba de trás encerrada não tira a da frente do lugar
            await Abrir(notas);
            NaFrente(notas);
            await Encerrar(financeiro);
            Assert.Equal(new[] { notas }, vm.Abertos);
            NaFrente(notas);

            // com uma conversa à vista nas Sessões, a tela continua nela
            await Abrir(gterm);
            ContaDeTeste.Conversa(ContaDoClaude, Notas, "Boleto", DateTime.Now.AddMinutes(-1));
            await vm.CarregarSessoesAsync();
            vm.VerSessoesCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.MostrarSessao);
            await Encerrar(gterm);
            Assert.True(vm.MostrarSessao);
            vm.VerProjetosCommand.Execute(null);
            vm.Ver(notas);
            Dispatcher.UIThread.RunJobs();

            // sem outra aba: o quadro do projeto que fechou, como sempre foi
            await Encerrar(notas);
            Assert.Empty(vm.Abertos);
            Assert.Same(notas, vm.Selecionado);
            Assert.True(vm.MostrarParado);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// O grupo Favoritos só existe com algum favorito à vista: a estrela do primeiro faz ele
    /// aparecer, aberto mesmo que tenha sido recolhido antes, e a do último faz ele sumir.
    /// </summary>
    [AvaloniaFact]
    public void FavoritosSoAparecemComAlgumFavorito()
    {
        Montar();
        var vm = new MainViewModel(new Dialogos());
        var financeiro = Projeto(vm, "Financeiro");
        var notas = Projeto(vm, "Notas");

        Titulo(vm, "Favoritos").AlternarCommand.Execute(null);
        Assert.True(Titulo(vm, "Favoritos").Recolhido);

        // tirar o último faz o grupo sumir, e o estado do cia fica sem favoritos
        vm.AlternarFavorito(financeiro);
        Assert.Equal(new[] { "Recentes", "DBISAM", "Private" }, Titulos(vm));
        Assert.Empty(Cia.LerEstado(Estado)!.Favoritos);

        // o primeiro traz o grupo de volta, aberto, com o favorito à vista
        vm.AlternarFavorito(notas);
        Assert.Equal(new[] { "Favoritos", "Recentes", "DBISAM", "Private" }, Titulos(vm));
        Assert.False(Titulo(vm, "Favoritos").Recolhido);
        Assert.Equal(new[] { "Notas" }, Nomes(vm, MainViewModel.GrupoFavoritos));

        // com o único favorito oculto também não há o que mostrar, e o menu ainda lista o grupo
        vm.AlternarOculto(notas);
        Assert.DoesNotContain("Favoritos", Titulos(vm));
        Assert.Contains(vm.GruposAVista(), g => g.Id == MainViewModel.GrupoFavoritos);
        vm.AlternarOculto(notas);
        Assert.Contains("Favoritos", Titulos(vm));
    }

    /// <summary>
    /// Ocultar tira o projeto de todos os grupos (o favorito guarda o número do cia) e o manda
    /// para Ocultos, no fim e fechado. A pesquisa ainda acha, e voltar devolve ao lugar dele.
    /// </summary>
    [AvaloniaFact]
    public void OcultarProjetoDaArvore()
    {
        Montar();
        var vm = new MainViewModel(new Dialogos());
        var financeiro = Projeto(vm, "Financeiro");
        var notas = Projeto(vm, "Notas");
        var gterm = Projeto(vm, "GTerm");
        vm.AlternarFavorito(notas);
        Titulo(vm, "DBISAM").AlternarCommand.Execute(null);
        Titulo(vm, "Recentes").AlternarCommand.Execute(null);
        var fiscal = vm.CriarGrupo("Fiscal");
        vm.MoverProjeto(gterm, fiscal);

        vm.AlternarOculto(financeiro);
        vm.AlternarOculto(gterm);
        Assert.Equal(new[] { "Favoritos", "Recentes", "Fiscal", "DBISAM", "Private", "Ocultos" }, Titulos(vm));
        Assert.True(Titulo(vm, "Ocultos").Recolhido);
        Assert.Equal(2, Titulo(vm, "Ocultos").Contagem);
        Assert.Equal(0, Titulo(vm, "Fiscal").Contagem);
        Assert.DoesNotContain(vm.Linhas.OfType<LinhaDoProjeto>(), l => l.Projeto == financeiro || l.Projeto == gterm);

        // Notas continua sendo o [2] do cia: o oculto guarda o número
        Assert.Equal("2", vm.Linhas.OfType<LinhaDoProjeto>().Single(l => l.Grupo == MainViewModel.GrupoFavoritos).Extra);

        // a pesquisa acha, porque procurar pelo nome é pedir para ver
        vm.Filtro = "fin";
        Assert.Equal(new[] { "Financeiro" }, Nomes(vm, MainViewModel.GrupoResultados));
        vm.Filtro = "";

        // abrindo o grupo Ocultos, e abrindo o app de novo, continuam lá
        Titulo(vm, "Ocultos").AlternarCommand.Execute(null);
        Assert.Equal(new[] { "Financeiro", "GTerm" }, Nomes(vm, MainViewModel.GrupoOcultos));
        Assert.Equal(new[] { "Financeiro", "GTerm" }, Nomes(new MainViewModel(new Dialogos()), MainViewModel.GrupoOcultos));

        // mostrar devolve ao grupo em que ele estava; sem nenhum oculto o grupo some
        vm.AlternarOculto(gterm);
        Assert.Equal(new[] { "GTerm" }, Nomes(vm, fiscal));
        vm.MoverProjeto(financeiro, "base:" + Bmsoft); // arrastar para fora também mostra
        Assert.Equal(new[] { "Financeiro", "Notas" }, Nomes(vm, "base:" + Bmsoft));
        Assert.DoesNotContain("Ocultos", Titulos(vm));
    }

    /// <summary>
    /// O mesmo nas Sessões: grupos e subgrupos das conversas, separados dos grupos dos
    /// projetos. A conversa do grupo sai do dia, fica nas Favoritas também, e o limite do cl
    /// não vale para ela. Ocultas vão para o fim, e nenhuma vira a primeira ao entrar.
    /// </summary>
    [AvaloniaFact]
    public async Task GruposEOcultasNasSessoes()
    {
        Montar();
        var boleto = ContaDeTeste.Conversa(ContaDoClaude, Notas, "Boleto do Sicoob", DateTime.Now.AddMinutes(-30));
        var quadro = ContaDeTeste.Conversa(ContaDoClaude, PastaDoGTerm, "Quadro do cia", DateTime.Now.AddDays(-1));
        var nota = ContaDeTeste.Conversa(ContaDoClaude, Financeiro, "Nota de ajuste", DateTime.Now.AddDays(-2));
        File.WriteAllText(EstadoDoCl, $$"""{ "favoritas": [ "{{quadro}}" ] }""");

        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            vm.VerSessoesCommand.Execute(null);
            Assert.True(await Esperar(() => vm.SessoesLidas));
            Dispatcher.UIThread.RunJobs();

            LinhaDaSessao Linha(string grupo, string id) =>
                vm.Linhas.OfType<LinhaDaSessao>().Single(l => l.Grupo == grupo && l.Sessao.Id == id);
            LinhaDaSessao Qualquer(string id) => vm.Linhas.OfType<LinhaDaSessao>().First(l => l.Sessao.Id == id);
            string[] Ids(string grupo) => vm.Linhas.OfType<LinhaDaSessao>().Where(l => l.Grupo == grupo).Select(l => l.Sessao.Id).ToArray();

            // grupo vazio aparece, para receber conversas, e o subgrupo recua
            var banco = vm.CriarGrupo("Banco", "#1F9D55");
            var sicoob = vm.CriarGrupo("Sicoob", null, banco);
            Assert.Equal(new[] { "Favoritas", "Banco", "Sicoob", "Hoje", "Esta semana" }, Titulos(vm));
            Assert.Equal(1, Titulo(vm, "Sicoob").Nivel);

            // os grupos das conversas não aparecem nos projetos
            vm.VerProjetosCommand.Execute(null);
            Assert.DoesNotContain("Banco", Titulos(vm));
            vm.VerSessoesCommand.Execute(null);

            // a conversa vai para o grupo e sai do dia dela
            vm.MoverConversa(Qualquer(boleto), sicoob);
            Assert.Equal(new[] { boleto }, Ids(sicoob));
            Assert.DoesNotContain("Hoje", Titulos(vm));
            Assert.Equal(1, Titulo(vm, "Banco").Contagem);

            // a favorita fica nas Favoritas e no grupo, com uma linha em cada
            vm.MoverConversa(Qualquer(quadro), banco);
            Assert.Equal(new[] { quadro }, Ids(banco));
            Assert.Equal(new[] { quadro }, Ids("s:favoritas"));

            // ao lado de outra, pela regra do arraste
            vm.MoverConversa(Qualquer(nota), banco);
            var destino = vm.OndeCai(Qualquer(nota), Linha(banco, quadro), depois: false);
            Assert.NotNull(destino);
            vm.Soltar(Linha(banco, nota), destino!);
            Assert.Equal(new[] { nota, quadro }, Ids(banco));

            // soltar num dia é voltar para o dia dela; no mesmo lugar não há o que fazer
            Assert.Null(vm.OndeCai(Linha(banco, nota), Titulo(vm, "Banco"), depois: false));
            vm.MoverConversa(Linha(banco, nota), "s:Esta semana");
            Assert.Contains("Esta semana", Titulos(vm));
            Assert.Equal(new[] { quadro }, Ids(banco));

            // o menu da conversa: mover, tirar do grupo e ocultar
            var menu = janela.MenuDe(Linha(sicoob, boleto));
            Assert.Contains("Mover para", Rotulos(menu));
            Assert.Contains("Tirar do grupo", Rotulos(menu));
            Assert.Contains("Ocultar da árvore", Rotulos(menu));
            var mover = menu.Items.OfType<MenuItem>().Single(m => m.Header as string == "Mover para");
            Assert.Contains("Banco", mover.Items.OfType<MenuItem>().Select(m => m.Header as string));

            // com o mouse de verdade, para o título de outro grupo
            Dispatcher.UIThread.RunJobs();
            Point Meio(Func<LinhaDaArvore, bool> qual)
            {
                var c = janela.GetVisualDescendants().OfType<ListBoxItem>()
                    .Single(i => i.DataContext is LinhaDaArvore l && qual(l));
                return c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), janela)!.Value;
            }
            var de = Meio(l => ReferenceEquals(l, Linha(sicoob, boleto)));
            var para = Meio(l => ReferenceEquals(l, Titulo(vm, "Banco")));
            janela.MouseDown(de, MouseButton.Left);
            janela.MouseMove(new Point(de.X, de.Y - 8), RawInputModifiers.LeftMouseButton);
            janela.MouseMove(para, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            Assert.True(Titulo(vm, "Banco").AlvoDeSoltar);
            janela.MouseUp(para, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { quadro, boleto }, Ids(banco));
            vm.MoverConversa(Linha(banco, boleto), sicoob);

            // oculta vai para o fim, fechada, e deixa de ser a primeira
            vm.AlternarOculta(Linha("s:favoritas", quadro));
            Assert.Equal("Ocultas", Titulos(vm)[^1]);
            Assert.True(Titulo(vm, "Ocultas").Recolhido);
            Assert.DoesNotContain("Favoritas", Titulos(vm));
            vm.VerProjetosCommand.Execute(null);
            vm.VerSessoesCommand.Execute(null);
            Assert.Equal(boleto, vm.SessaoAVista!.Sessao.Id);
            Assert.Same(vm.SessaoAVista, vm.LinhaSelecionada);

            // a pesquisa abre os grupos e acha as ocultas
            vm.Filtro = "quadro";
            Assert.Equal(new[] { quadro }, vm.Linhas.OfType<LinhaDaSessao>().Select(l => l.Sessao.Id));
            vm.Filtro = "";

            // tudo gravado, e a escolha continua de pé depois de reabrir
            var ws = WorkspaceStore.Load();
            Assert.Equal(new[] { quadro }, ws.SessoesOcultas);
            Assert.Equal(new[] { boleto }, ws.GruposDasSessoes.Single(g => g.Id == sicoob).Itens);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// Excluir a conversa: depois de confirmar, tudo o que é dela vai para a Lixeira, o
    /// transcript primeiro, e nada das outras. Some dos grupos, das ocultas e das favoritas do
    /// cl, e a linha seguinte vem para o quadro. Aberta não se exclui, nem se abriu enquanto a
    /// pergunta estava na tela.
    /// </summary>
    [AvaloniaFact]
    public async Task ExcluirConversaMandaTudoParaALixeira()
    {
        Montar();
        var quadro = ContaDeTeste.Conversa(ContaDoClaude, PastaDoGTerm, "Quadro do cia", DateTime.Now.AddMinutes(-10));
        var boleto = ContaDeTeste.Conversa(ContaDoClaude, Notas, "Boleto do Sicoob", DateTime.Now.AddMinutes(-30));
        var nota = ContaDeTeste.Conversa(ContaDoClaude, Financeiro, "Nota de ajuste", DateTime.Now.AddMinutes(-40));
        File.WriteAllText(EstadoDoCl, $$"""{ "favoritas": [ "{{quadro}}" ], "ordem": "data" }""");

        var transcript = Path.Combine(ContaDoClaude, "projects", SessoesDoClaude.Chave(PastaDoGTerm), quadro + ".jsonl");
        var dela = Path.ChangeExtension(transcript, null);
        var historico = Path.Combine(ContaDoClaude, "file-history", quadro);
        var ambiente = Path.Combine(ContaDoClaude, "session-env", quadro);
        var job = Path.Combine(ContaDoClaude, "jobs", quadro[..8]);
        var daOutra = Path.Combine(ContaDoClaude, "file-history", nota);
        foreach (var pasta in new[] { Path.Combine(dela, "subagents"), historico, ambiente, job, daOutra })
            Directory.CreateDirectory(pasta);
        File.WriteAllText(Path.Combine(job, "state.json"), "{}");

        var dialogos = new Dialogos();
        var vm = new MainViewModel(dialogos) { ClaudeRodando = _ => true };
        var lixeira = new List<string>();
        void Apagar(string caminho)
        {
            lixeira.Add(caminho);
            if (Directory.Exists(caminho)) Directory.Delete(caminho, true);
            else File.Delete(caminho);
        }
        vm.MandarParaLixeira = Apagar;

        try
        {
            vm.VerSessoesCommand.Execute(null);
            Assert.True(await Esperar(() => vm.SessoesLidas && vm.SessaoAVista is not null));

            LinhaDaSessao Linha(string id) => vm.Linhas.OfType<LinhaDaSessao>().First(l => l.Sessao.Id == id);
            string[] Ids() => vm.Linhas.OfType<LinhaDaSessao>().Select(l => l.Sessao.Id).Distinct().ToArray();

            var banco = vm.CriarGrupo("Banco");
            vm.MoverConversa(Linha(quadro), banco);
            vm.AlternarOculta(Linha(nota));
            Titulo(vm, "Ocultas").AlternarCommand.Execute(null);
            Assert.Equal(quadro, vm.SessaoAVista!.Sessao.Id);

            // desistir não mexe em nada, e a pergunta diz o que vai acontecer
            await Linha(quadro).ExcluirCommand.ExecuteAsync(null);
            Assert.Equal(1, dialogos.Perguntas);
            Assert.Contains("“Quadro do cia”, de GTerm", dialogos.Pergunta);
            Assert.Contains("Lixeira", dialogos.Pergunta);
            Assert.Contains("job em segundo plano", dialogos.Pergunta);
            Assert.Empty(lixeira);

            // aberta, o item fica apagado e diz o motivo
            var linha = Linha(quadro);
            var fechada = linha.Sessao;
            linha.Sessao = fechada with { Pid = 42 };
            Assert.False(linha.ExcluirCommand.CanExecute(null));
            Assert.Equal("Excluir conversa (está aberta)", linha.RotuloDeExcluir);
            linha.Sessao = fechada;
            Assert.True(linha.ExcluirCommand.CanExecute(null));
            Assert.Equal("Excluir conversa…", linha.RotuloDeExcluir);

            // abriu enquanto a pergunta estava na tela
            dialogos.Resposta = true;
            var abertura = Path.Combine(ContaDoClaude, "sessions", "42.json");
            Directory.CreateDirectory(Path.GetDirectoryName(abertura)!);
            File.WriteAllText(abertura, $$"""{ "pid": 42, "sessionId": "{{quadro}}" }""");
            await linha.ExcluirCommand.ExecuteAsync(null);
            Assert.Contains("feche antes de excluir", vm.Aviso);
            Assert.Empty(lixeira);
            File.Delete(abertura);

            // a Lixeira recusou: a conversa fica, e o motivo aparece
            vm.MandarParaLixeira = _ => throw new IOException("arquivo em uso");
            await linha.ExcluirCommand.ExecuteAsync(null);
            Assert.Contains("arquivo em uso", vm.Aviso);
            Assert.Contains(quadro, Ids());
            vm.MandarParaLixeira = Apagar;

            // a da frente: vai tudo dela, o transcript primeiro, e a seguinte vem para o quadro
            await linha.ExcluirCommand.ExecuteAsync(null);
            Assert.Equal(new[] { transcript, dela, historico, ambiente, job }, lixeira);
            Assert.All(lixeira, c => Assert.False(File.Exists(c) || Directory.Exists(c)));
            Assert.True(Directory.Exists(daOutra));
            Assert.Equal(new[] { boleto, nota }, Ids());
            Assert.Equal(boleto, vm.SessaoAVista!.Sessao.Id);
            Assert.Same(vm.SessaoAVista, vm.LinhaSelecionada);

            // o que o GTerm e o cl lembravam dela: o resto do estado do cl fica como estava
            var estado = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(EstadoDoCl))!;
            Assert.Empty(estado["favoritas"]!.AsArray());
            Assert.Equal("data", (string?)estado["ordem"]);
            Assert.Empty(WorkspaceStore.Load().GruposDasSessoes.Single(g => g.Id == banco).Itens);

            // a que não está à vista não troca o quadro
            await Linha(nota).ExcluirCommand.ExecuteAsync(null);
            Assert.Equal(boleto, vm.SessaoAVista!.Sessao.Id);
            Assert.Empty(WorkspaceStore.Load().SessoesOcultas);

            // a última: sem conversa, sem quadro
            await Linha(boleto).ExcluirCommand.ExecuteAsync(null);
            Assert.Empty(Ids());
            Assert.Null(vm.SessaoAVista);

            // relidas do disco, não voltam
            await vm.CarregarSessoesAsync();
            Assert.Empty(Ids());
        }
        finally
        {
            vm.EncerrarTudo();
        }
    }

    /// <summary>
    /// Os menus da árvore com o ícone de cada ação, como os do GRepos e do GRemote: toda linha,
    /// nos dois modos e nos submenus, com o glifo e a cor da pílula. Só as marcas de "Grupos à
    /// vista" ficam sem, porque o lugar é da marca. O tema chega à janela do menu.
    /// </summary>
    [AvaloniaFact]
    public async Task MenusDaArvoreComIcone()
    {
        Montar();
        ContaDeTeste.Conversa(ContaDoClaude, Notas, "Boleto do Sicoob", DateTime.Now.AddMinutes(-30));
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            vm.CriarGrupo("Fiscal");
            var favorito = vm.Linhas.OfType<LinhaDoProjeto>().First(l => l.Grupo == MainViewModel.GrupoFavoritos);

            static IEnumerable<MenuItem> Itens(IEnumerable<object?> itens) => itens.OfType<MenuItem>()
                .SelectMany(m => m.Header is "Grupos à vista" ? new[] { m } : Itens(m.Items).Prepend(m));
            static void TodosComIcone(MenuFlyout menu) => Assert.All(Itens(menu.Items), m => Assert.NotNull(m.Icon));
            static TextBlock Icone(MenuFlyout menu, string rotulo) =>
                (TextBlock)Itens(menu.Items).Single(m => m.Header as string == rotulo).Icon!;

            var doProjeto = janela.MenuDe(favorito);
            TodosComIcone(doProjeto);
            Assert.Contains("verde", Icone(doProjeto, "Abrir o Claude").Classes);
            Assert.Contains("amarelo", Icone(doProjeto, "Pedido do Mantis…").Classes);
            Assert.Equal(favorito.Projeto.GlifoDoFavorito, Icone(doProjeto, "Tirar dos favoritos").Text);

            TodosComIcone(janela.MenuDe(Titulo(vm, "Fiscal")));
            TodosComIcone(janela.MenuDe(Titulo(vm, "DBISAM")));
            TodosComIcone(janela.MenuDe(Titulo(vm, "Favoritos")));
            TodosComIcone(janela.MenuDe(null));

            // o menu de verdade, na janela dele
            doProjeto.ShowAt(janela);
            Dispatcher.UIThread.RunJobs();
            var raiz = TopLevel.GetTopLevel(doProjeto.Items.OfType<MenuItem>().First())!;
            var glifo = Icone(doProjeto, "Abrir o Claude");
            Assert.Contains("Segoe Fluent Icons", glifo.FontFamily.ToString());
            Assert.Equal(Avalonia.Media.TextTrimming.None, glifo.TextTrimming);
            Assert.Equal(14, glifo.FontSize);
            Assert.True(janela.TryFindResource("Green", janela.ActualThemeVariant, out var verde));
            Assert.Same(verde, glifo.Foreground);
            Foto(raiz, "menu-projeto.png");
            doProjeto.Hide();
            Dispatcher.UIThread.RunJobs();

            var doGrupo = janela.MenuDe(Titulo(vm, "DBISAM"));
            doGrupo.ShowAt(janela);
            Dispatcher.UIThread.RunJobs();
            Foto(TopLevel.GetTopLevel(doGrupo.Items.OfType<MenuItem>().First())!, "menu-grupo.png");
            doGrupo.Hide();
            Dispatcher.UIThread.RunJobs();

            vm.VerSessoesCommand.Execute(null);
            Assert.True(await Esperar(() => vm.SessoesLidas && vm.Linhas.OfType<LinhaDaSessao>().Any()));
            var doSessao = janela.MenuDe(vm.Linhas.OfType<LinhaDaSessao>().First());
            TodosComIcone(doSessao);
            Assert.Contains("vermelho", Icone(doSessao, "Excluir conversa…").Classes);

            doSessao.ShowAt(janela);
            Dispatcher.UIThread.RunJobs();
            Foto(TopLevel.GetTopLevel(doSessao.Items.OfType<MenuItem>().First())!, "menu-conversa.png");
            doSessao.Hide();
            Dispatcher.UIThread.RunJobs();
            Foto(janela, "conversa-com-excluir.png");
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>O menu da linha é montado na hora, com os grupos e o que vale para ela.</summary>
    [AvaloniaFact]
    public void MenuDaArvoreMontadoNaHora()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var fiscal = vm.CriarGrupo("Fiscal");
            Titulo(vm, "DBISAM").AlternarCommand.Execute(null);

            // nenhuma linha carrega menu pronto: o "Mover para" muda com os grupos
            Assert.DoesNotContain(janela.GetVisualDescendants().OfType<Border>(),
                b => b.Classes.Contains("linha") && b.ContextMenu is not null);

            var linha = vm.Linhas.OfType<LinhaDoProjeto>().First(l => l.Grupo == MainViewModel.GrupoFavoritos);
            var menu = Rotulos(janela.MenuDe(linha));
            Assert.Contains("Pedido do Mantis…", menu);
            Assert.Contains("Mover para cima", menu);
            Assert.Contains("Tirar dos favoritos", menu);
            Assert.Contains("Ocultar da árvore", menu);
            Assert.DoesNotContain("Encerrar o Claude", menu);

            // o projeto da Private não tem pedido, e a base dos outros não é destino
            var gterm = Projeto(vm, "GTerm");
            vm.MoverProjeto(gterm, fiscal);
            var noGrupo = vm.Linhas.OfType<LinhaDoProjeto>().Single(l => l.Projeto == gterm);
            var dele = janela.MenuDe(noGrupo);
            Assert.DoesNotContain("Pedido do Mantis…", Rotulos(dele));
            var destinos = vm.DestinosDe(noGrupo).Select(d => d.Grupo.Nome).ToArray();
            Assert.Equal(new[] { "Private" }, destinos); // Fiscal é onde ele já está

            // o título: o do usuário edita e exclui, a base só cor, o fixo só cria grupo. Todos
            // podem sair da árvore, e fora das linhas só dá para trazer um de volta
            Assert.Equal(new[] { "Novo subgrupo em Fiscal…", "Editar grupo… (nome, cor e onde fica)", "Excluir grupo…", "Ocultar este grupo", "Grupos à vista" },
                Rotulos(janela.MenuDe(Titulo(vm, "Fiscal"))));
            Assert.Equal(new[] { "Novo subgrupo em DBISAM…", "Cor…", "Ocultar este grupo", "Grupos à vista" }, Rotulos(janela.MenuDe(Titulo(vm, "DBISAM"))));
            Assert.Equal(new[] { "Novo grupo…", "Ocultar este grupo", "Grupos à vista" }, Rotulos(janela.MenuDe(Titulo(vm, "Favoritos"))));
            Assert.Equal(new[] { "Novo grupo…", "Grupos à vista" }, Rotulos(janela.MenuDe(null)));

            // Resultados não é um grupo de verdade: não tem o que ocultar
            vm.Filtro = "notas";
            Assert.Equal(new[] { "Novo grupo…", "Grupos à vista" }, Rotulos(janela.MenuDe(Titulo(vm, "Resultados"))));
            vm.Filtro = "";
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// Mostrar ou não um grupo, fixo ou do usuário: sai da árvore com o que está dentro, a
    /// pesquisa continua achando, fica gravado e volta pelo menu "Grupos à vista", marcado
    /// com o que está à vista. Quem sai não recebe mais nada pelo "Mover para".
    /// </summary>
    [AvaloniaFact]
    public void EsconderGruposDaArvore()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var financeiro = Projeto(vm, "Financeiro");
            vm.AlternarOculto(Projeto(vm, "GTerm"));
            var fiscal = vm.CriarGrupo("Fiscal");
            var nfe = vm.CriarGrupo("NFe", null, fiscal);
            vm.MoverProjeto(Projeto(vm, "Notas"), nfe);
            Assert.Equal(new[] { "Favoritos", "Recentes", "Fiscal", "NFe", "DBISAM", "Private", "Ocultos" }, Titulos(vm));

            GrupoAVista Marca(string nome) => vm.GruposAVista().Single(g => g.Nome.Trim() == nome);
            Assert.Equal(new[] { "Favoritos", "Recentes", "DBISAM", "Fiscal", "   NFe", "Private", "Ocultos" },
                vm.GruposAVista().Select(g => g.Nome));
            Assert.All(vm.GruposAVista(), g => Assert.True(g.Marcado));

            // o caso que motivou: Recentes e Ocultos fora da árvore
            vm.MostrarOuEsconderGrupo(MainViewModel.GrupoRecentes);
            vm.MostrarOuEsconderGrupo(MainViewModel.GrupoOcultos);
            Assert.Equal(new[] { "Favoritos", "Fiscal", "NFe", "DBISAM", "Private" }, Titulos(vm));
            Assert.False(Marca("Recentes").Marcado);
            Assert.False(Marca("Ocultos").Marcado);
            Assert.True(Marca("Favoritos").Marcado);

            // quem está na base continua contado; os recentes continuam sendo gravados
            Assert.Equal(new[] { MainViewModel.GrupoRecentes, MainViewModel.GrupoOcultos }, WorkspaceStore.Load().GruposEscondidos);
            Assert.Equal(new[] { "Favoritos", "Fiscal", "NFe", "DBISAM", "Private" }, Titulos(new MainViewModel(new Dialogos())));

            // a pesquisa acha o oculto, com o grupo Ocultos fora da árvore
            vm.Filtro = "gterm";
            Assert.Equal(new[] { "GTerm" }, Nomes(vm, MainViewModel.GrupoResultados));
            vm.Filtro = "";

            // o marcado do menu é o estado do grupo, e o clique troca
            var lista = janela.MenuDe(Titulo(vm, "Favoritos")).Items.OfType<MenuItem>().Single(m => m.Header as string == "Grupos à vista");
            var recentes = lista.Items.OfType<MenuItem>().Single(m => m.Header as string == "Recentes");
            Assert.Equal(MenuItemToggleType.CheckBox, recentes.ToggleType);
            Assert.False(recentes.IsChecked);
            Assert.True(lista.Items.OfType<MenuItem>().Single(m => m.Header as string == "Favoritos").IsChecked);

            // grupo do usuário sai com o que está dentro, e a contagem do pai acompanha o filho
            Assert.Equal(1, Titulo(vm, "Fiscal").Contagem);
            vm.MostrarOuEsconderGrupo(nfe);
            Assert.DoesNotContain("NFe", Titulos(vm));
            Assert.Equal(0, Titulo(vm, "Fiscal").Contagem);
            vm.MostrarOuEsconderGrupo(nfe);
            vm.MostrarOuEsconderGrupo(fiscal);
            Assert.Equal(new[] { "Favoritos", "DBISAM", "Private" }, Titulos(vm));

            // o "Mover para" não leva para um grupo fora da árvore
            var linha = vm.Linhas.OfType<LinhaDoProjeto>().First(l => l.Projeto == financeiro);
            Assert.DoesNotContain(vm.DestinosDe(linha), d => d.Grupo.Id == fiscal || d.Grupo.Id == nfe);

            // criar um subgrupo dentro de quem está fora traz o pai de volta
            vm.CriarGrupo("Boleto", null, fiscal);
            Assert.Contains("Fiscal", Titulos(vm));
            Assert.Contains("Boleto", Titulos(vm));

            // tudo fora da árvore: a lista fica vazia, e o clique direito nela ainda traz de volta
            foreach (var g in vm.GruposAVista().Where(g => g.Marcado)) vm.MostrarOuEsconderGrupo(g.Id);
            Assert.Empty(vm.Linhas);
            Dispatcher.UIThread.RunJobs();

            var arvore = janela.FindControl<ListBox>("Lista")!;
            var pedidos = 0;
            arvore.AddHandler(Control.ContextRequestedEvent, (_, _) => pedidos++, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
            var meio = arvore.TranslatePoint(new Point(arvore.Bounds.Width / 2, arvore.Bounds.Height / 2), janela)!.Value;
            janela.MouseDown(meio, MouseButton.Right);
            janela.MouseUp(meio, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, pedidos);
            Assert.Contains("Grupos à vista", Rotulos(janela.MenuDe(null)));
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// Nas Sessões vale o mesmo: um dia, as Favoritas ou as Ocultas fora da árvore. O dia fora
    /// não gasta o limite de conversas, a favorita não vira a primeira com as Favoritas fora, e
    /// os grupos de cada modo são marcados à parte.
    /// </summary>
    [AvaloniaFact]
    public async Task EsconderGruposNasSessoes()
    {
        Montar();
        var boleto = ContaDeTeste.Conversa(ContaDoClaude, Notas, "Boleto do Sicoob", DateTime.Now.AddMinutes(-30));
        var quadro = ContaDeTeste.Conversa(ContaDoClaude, PastaDoGTerm, "Quadro do cia", DateTime.Now.AddDays(-1));
        var nota = ContaDeTeste.Conversa(ContaDoClaude, Financeiro, "Nota de ajuste", DateTime.Now.AddDays(-30));
        File.WriteAllText(EstadoDoCl, $$"""{ "favoritas": [ "{{quadro}}" ] }""");

        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            vm.VerSessoesCommand.Execute(null);
            Assert.True(await Esperar(() => vm.SessoesLidas));
            Dispatcher.UIThread.RunJobs();

            string[] Ids() => vm.Linhas.OfType<LinhaDaSessao>().Select(l => l.Sessao.Id).ToArray();
            Assert.Equal(new[] { "Favoritas", "Hoje", "Mais antigas" }, Titulos(vm));
            Assert.Equal(new[] { "Favoritas", "Hoje", "Ontem", "Esta semana", "Mais antigas", "Ocultas" },
                vm.GruposAVista().Select(g => g.Nome));

            // um dia sai da árvore
            vm.MostrarOuEsconderGrupo("s:Mais antigas");
            Assert.Equal(new[] { "Favoritas", "Hoje" }, Titulos(vm));
            Assert.Equal(new[] { quadro, boleto }, Ids());

            // a pesquisa ainda acha, e fora dela o grupo continua de fora
            vm.Filtro = "ajuste";
            Assert.Equal(new[] { nota }, Ids());
            vm.Filtro = "";
            Assert.Equal(new[] { "Favoritas", "Hoje" }, Titulos(vm));

            // com as Favoritas fora, a primeira é a primeira da árvore
            vm.MostrarOuEsconderGrupo("s:favoritas");
            vm.VerProjetosCommand.Execute(null);
            Assert.Equal(new[] { "Favoritos", "Recentes", "DBISAM", "Private" }, Titulos(vm)); // nada muda nos projetos
            vm.VerSessoesCommand.Execute(null);
            Assert.Equal(boleto, vm.SessaoAVista!.Sessao.Id);
            Assert.Same(vm.SessaoAVista, vm.LinhaSelecionada);

            // a favorita não some junto com as Favoritas: volta para o dia dela
            Assert.Equal(new[] { "Hoje", "Ontem" }, Titulos(vm));
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    [Fact]
    public void GruposEmArvoreComoNoGRepos()
    {
        Grupo G(string id, string nome, string? pai = null) => new() { Id = id, Nome = nome, PaiId = pai };
        var todos = new List<Grupo> { G("b", "Banco"), G("a", "Arquivo", "z"), G("s", "Sicoob", "b"), G("i", "Itaú", "b"), G("x", "Solto", "sumiu") };

        Assert.Equal(new[] { "Arquivo", "Banco", "Solto" }, GrupoArvore.Filhos(todos, null).Select(g => g.Nome)); // pai que sumiu volta à raiz
        Assert.Equal(new[] { "Itaú", "Sicoob" }, GrupoArvore.Filhos(todos, "b").Select(g => g.Nome));
        Assert.Equal(new[] { "Arquivo", "Banco", "   Itaú", "   Sicoob", "Solto" }, GrupoArvore.EmOrdem(todos).Select(g => g.Recuado));
        Assert.Equal("Banco / Sicoob", GrupoArvore.EmOrdem(todos).Single(g => g.Grupo.Id == "s").Caminho);
        Assert.Equal(new[] { "b", "s", "i" }.OrderBy(x => x), GrupoArvore.ComDescendentes(todos, "b").OrderBy(x => x));
        Assert.Equal(new[] { "s", "b" }, GrupoArvore.Ancestrais(todos, "s").Select(g => g.Id));
        Assert.False(GrupoArvore.PodeFicarDentro(todos, "b", "s"));
        Assert.False(GrupoArvore.PodeFicarDentro(todos, "b", "b"));
        Assert.True(GrupoArvore.PodeFicarDentro(todos, "s", "x"));

        // um ciclo gravado à mão no JSON não some nem trava
        var ciclo = new List<Grupo> { G("1", "Um", "2"), G("2", "Dois", "1") };
        Assert.Equal(2, GrupoArvore.EmOrdem(ciclo).Count);

        Assert.Equal(GroupPalette.Cores[1], GroupPalette.ProximaLivre(new[] { GroupPalette.Cores[0] }));
        Assert.Equal(PaletaDeCores.Cores.Count, PaletaDeCores.Cores.Distinct().Count());
        Assert.Equal(GroupPalette.Cores, PaletaDeCores.Cores.Take(GroupPalette.Cores.Length));
    }

    /// <summary>
    /// Sem a fonte de ícones nada dá erro: o Windows acha a maioria dos glifos em outra fonte e
    /// só alguns viram quadradinho (aconteceu no GRepos). Os da Nerd Font têm a classe nerd.
    /// </summary>
    [AvaloniaFact]
    public void GlifosUsamAFonteDeIcones()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Dispatcher.UIThread.RunJobs();
            var glifos = janela.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("glifo")).ToList();
            Assert.True(glifos.Count >= 10, $"só {glifos.Count} glifos");
            Assert.All(glifos, t => Assert.Contains("Segoe Fluent Icons", t.FontFamily.ToString()));
            Assert.All(glifos, t => Assert.False(string.IsNullOrEmpty(t.Text)));
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// Arrastar um favorito não mexe na seleção da lista: a cada troca de lugar a linha escolhida
    /// saía e voltava (o Move vira tirar e pôr), e a lista piscava. E o estado do cia relido no
    /// meio do arraste (o vigia, depois de uma estrela ou de um recente gravado) espera soltar:
    /// antes a ordem voltava à gravada e, no passo seguinte, pulava de novo para o mouse.
    /// </summary>
    [AvaloniaFact]
    public void ArrastarFavoritoNaoPiscaALista()
    {
        Montar();
        var janela = new MainWindow();
        var vm = (MainViewModel)janela.DataContext!;
        try
        {
            janela.Show();
            Projeto(vm, "Notas").FavoritarCommand.Execute(null);
            Projeto(vm, "GTerm").FavoritarCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var lista = janela.FindControl<ListBox>("Lista")!;

            Point Linha(string nome)
            {
                var item = janela.GetVisualDescendants().OfType<ListBoxItem>().Single(i =>
                    i.IsVisible && i.DataContext is LinhaDoProjeto { NosFavoritos: true } l && l.Projeto.Nome == nome);
                return item.TranslatePoint(new Point(60, item.Bounds.Height / 2), janela)!.Value;
            }

            var de = Linha("GTerm");
            janela.MouseDown(de, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("GTerm", vm.Selecionado?.Nome);
            var selecionada = lista.SelectedItem;
            var trocas = 0;
            lista.SelectionChanged += (_, _) => trocas++;

            // sobe devagar, como a mão; no meio, o vigia do estado do cia relê o arquivo
            var ordens = new List<string>();
            void Anotar()
            {
                var ordem = string.Join(",", Nomes(vm, MainViewModel.GrupoFavoritos));
                if (ordens.Count == 0 || ordens[^1] != ordem) ordens.Add(ordem);
            }
            for (var y = de.Y - 2; y >= de.Y - 60; y -= 2)
            {
                janela.MouseMove(new Point(de.X, y), RawInputModifiers.LeftMouseButton);
                Dispatcher.UIThread.RunJobs();
                Anotar();
                if (y >= de.Y - 40) continue;
                vm.Reler();
                Dispatcher.UIThread.RunJobs();
                Anotar();
            }
            // subiu uma linha de cada vez, sem nunca voltar à ordem gravada no caminho
            Assert.Equal(new[] { "Financeiro,GTerm,Notas", "GTerm,Financeiro,Notas" }, ordens.Where(o => o != "Financeiro,Notas,GTerm"));
            Assert.Equal(0, trocas);
            Assert.Same(selecionada, lista.SelectedItem);

            // ao soltar, a ordem nova é gravada e a releitura que esperou não a desfaz
            janela.MouseUp(new Point(de.X, de.Y - 60), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.Arrastando);
            Assert.Equal(new[] { PastaDoGTerm, Financeiro, Notas }, Cia.LerEstado(Estado)!.Favoritos);
            Assert.Equal(new[] { "GTerm", "Financeiro", "Notas" }, Nomes(vm, MainViewModel.GrupoFavoritos));
            Assert.Equal("GTerm", vm.Selecionado?.Nome);
            Assert.Same(selecionada, lista.SelectedItem);
        }
        finally
        {
            vm.EncerrarTudo();
            janela.Close();
        }
    }

    /// <summary>
    /// A cor vem da classe, como no GRepos, e desligado é cinza, qualquer que seja a cor: só
    /// baixar a opacidade deixava a pílula com cara de clicável (o Commit do GRepos).
    /// </summary>
    [AvaloniaFact]
    public void PilulaTemACorDaClasseEDesligadaFicaCinza()
    {
        var glifo = new TextBlock { Text = Glifos.Compactar, Classes = { "glifo" } };
        var texto = new TextBlock { Text = "Compactar" };
        var botao = new Button
        {
            Classes = { "pilula", "verdeAgua" },
            Content = new StackPanel { Classes = { "comIcone" }, Children = { glifo, texto } },
        };
        var janela = new Window { Width = 300, Height = 120, Content = botao };
        janela.Show();
        Dispatcher.UIThread.RunJobs();

        Avalonia.Media.Color Cor(string recurso) =>
            Avalonia.Controls.ResourceNodeExtensions.TryFindResource(botao, recurso, botao.ActualThemeVariant, out var pincel)
                ? ((Avalonia.Media.ISolidColorBrush)pincel!).Color
                : throw new InvalidOperationException($"sem o recurso {recurso}");
        static Avalonia.Media.Color? CorDe(TextBlock t) => (t.Foreground as Avalonia.Media.ISolidColorBrush)?.Color;

        Assert.Equal(24, botao.Bounds.Height);
        Assert.Equal(Cor("Teal"), CorDe(texto));
        Assert.Equal(Cor("Teal"), CorDe(glifo));
        Assert.Equal(Avalonia.Media.Color.Parse("#240E9384"), ((Avalonia.Media.ISolidColorBrush)botao.Background!).Color);
        botao.IsEnabled = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Cor("TextFaint"), CorDe(texto));
        Assert.Equal(Cor("TextFaint"), CorDe(glifo));
        janela.Close();
    }
}
