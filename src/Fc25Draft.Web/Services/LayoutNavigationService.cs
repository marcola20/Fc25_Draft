using Fc25Draft.Core.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using Fc25Draft.Web.Models.Navigation;

namespace Fc25Draft.Web.Services;

public class LayoutNavigationService
{
    private readonly AbasEscondidas _escondidas;

    public LayoutNavigationService(AbasEscondidas escondidas)
    {
        _escondidas = escondidas;
    }

    /// <summary>A Central é a página inicial: não dá para esconder.</summary>
    private static readonly HashSet<string> NuncaEscondidas = new(StringComparer.OrdinalIgnoreCase) { "/home" };

    // Menu por assunto. O título de cada item vira o título do cabeçalho e o caminho "Início › grupo ›
    // página" das telas que não têm PageDefinition própria (ver GetPageDefinition).
    private static readonly IReadOnlyList<MenuGroup> MenuDefinition = new List<MenuGroup>
    {
        new("Início", new List<MenuItem>
        {
            new("Central CBFV", "/home", "house", MatchPrefix: true),
            new("Plantão CBFV", "/plantao", "megaphone"),
            new("Novidades do Site", "/anuncios", "sparkles"),
            new("Minha Área", "/minha-area", "user"),
            new("Manual do Técnico", "/manual", "book-open")
        }),
        new("Competições", new List<MenuItem>
        {
            new("Liga", "/liga", "list-ordered", MatchPrefix: true),
            new("Bolão da rodada", "/bolao", "target", MatchPrefix: true),
            new("Prêmios da Temporada", "/premios", "star"),
            new("Power Ranking", "/power-ranking", "activity"),
            new("Diretoria", "/diretoria", "briefcase"),
            new("Reta final", "/liga/reta-final", "flag"),
            new("Simulação", "/liga/simulacao", "calculator"),
            new("Sorteio da Copa", "/copa/sorteio", "shuffle"),
            new("Edições", "/liga/edicoes", "calendar"),
            new("Formato da Competição", "/formato", "layout-grid"),
            new("Regulamento", "/regulamento", "file-text"),
            new("Premiação", "/premiacao", "banknote")
        }),
        new("Clubes e Jogadores", new List<MenuItem>
        {
            new("Elencos", "/times/elencos", "users"),
            new("Jogadores", "/players", "user"),
            new("Comparar Jogadores", "/jogadores/comparar", "arrow-left-right"),
            new("Treinadores", "/treinadores", "briefcase"),
            new("Clássicos", "/classicos", "flame"),
            new("Entrevista Coletiva", "/coletiva", "megaphone"),
            new("Ídolos dos Clubes", "/idolos", "crown"),
            new("Associação de Treinadores", "/associacao", "landmark"),
            new("Valor de Elenco", "/times/caixa", "banknote"),
            new("Virada de Temporada", "/virada", "refresh-cw"),
            new("Como o overall é calculado", "/overall", "calculator")
        }),
        new("Academias", new List<MenuItem>
        {
            new("Minha Academia", "/minha-academia", "school"),
            new("Academias e Leilões", "/academias", "sprout"),
            new("Sorteio dos Atletas", "/academias/sorteio", "shuffle")
        }),
        new("Mercado", new List<MenuItem>
        {
            new("Leilão", "/mercado", "gavel"),
            new("Lista de Transferências", "/mercado/lista", "tag"),
            new("Termômetro do Mercado", "/mercado/termometro", "thermometer"),
            new("Sobe e Desce", "/mercado/sobe-e-desce", "arrow-up-down"),
            new("Histórico de Transferências", "/market/transfers", "arrow-left-right", MatchPrefix: true),
            new("Histórico de Lances", "/mercado/historico", "history")
        }),
        new("Draft", new List<MenuItem>
        {
            new("Controle do Draft", "/draft/controle", "flag", MatchPrefix: true),
            new("Informações do Draft", "/draft/info", "file-text"),
            new("Pré-Draft", "/draft/pre-draft", "star"),
            new("Jogadores Protegidos", "/draft/protecao", "shield"),
            new("Escolha Automática", "/draft/automatico", "list-checks"),
            new("Picks do Draft", "/picks", "tag"),
            new("Loteria do Draft", "/loteria", "ticket")
        }),
        new("Álbum", new List<MenuItem>
        {
            new("Álbum de Figurinhas", "/album", "images"),
            new("Trocas", "/album/trocas", "arrow-left-right"),
            new("Colecionadores", "/album/colecionadores", "award")
        }),
        new("História", new List<MenuItem>
        {
            new("Hall da Fama", "/hall-of-fame", "award"),
            new("Recordes", "/liga/recordes", "star"),
            new("Ranking de Clubes", "/ranking-clubes", "chart-column")
        }),
        new("Admin · Temporada", new List<MenuItem>
        {
            new("Gerenciar Liga", "/admin/liga", "wrench"),
            new("Virada de Temporada", "/admin/temporada", "refresh-cw"),
            new("Resultados Pendentes", "/admin/resultados-pendentes", "lock"),
            new("Resumo da Rodada", "/admin/resumo-rodada", "message-square"),
            new("Stats da Temporada", "/admin/stats-temporada", "chart-column"),
            new("Mosaico", "/admin/mosaicos", "layout-grid"),
            new("Gerenciar Hall da Fama", "/admin/hall-of-fame", "award"),
            new("Jogos Anotados", "/admin/jogos-anotados", "clipboard-list"),
            new("Gerenciar Premiação", "/admin/premiacao", "banknote"),
            new("Metas da Diretoria", "/admin/diretoria", "briefcase"),
            new("Clássicos", "/admin/classicos", "flame"),
            new("Entrevista Coletiva", "/admin/coletiva", "message-square"),
            new("Prêmios da Temporada", "/admin/premios", "star"),
            new("Gerenciar Regulamento", "/admin/regulamento", "file-text"),
            new("Anúncios", "/admin/anuncios", "megaphone"),
            new("Chat de Dúvidas", "/admin/chat", "message-circle"),
            new("Eleição da Associação", "/admin/associacao", "vote"),
            new("Artes automáticas", "/admin/artes", "camera")
        }, RequiredRole: "Admin", CollapseByDefault: true, Area: AreaAdmin.Temporada),
        new("Admin · Academias", new List<MenuItem>
        {
            new("Academias", "/admin/academias", "sprout"),
            new("Sorteio das Academias", "/admin/academias/sorteio", "shuffle"),
            new("PD das Academias", "/admin/academias/pd", "trending-up"),
            new("Treino da Semana", "/admin/treinos", "activity")
        }, RequiredRole: "Admin", CollapseByDefault: true, Area: AreaAdmin.Academias),
        new("Admin · Mercado", new List<MenuItem>
        {
            new("Negociações", "/admin/negociacoes", "repeat"),
            new("Ciclos do Leilão", "/admin/ciclos", "settings"),
            new("Evolução na Venda Rápida", "/admin/venda-rapida", "trending-up"),
            new("Log de Ações", "/admin/log-acoes", "list")
        }, RequiredRole: "Admin", CollapseByDefault: true, Area: AreaAdmin.Mercado),
        new("Admin · Draft", new List<MenuItem>
        {
            new("Rodar a Loteria", "/admin/loteria", "ticket"),
            new("Draft de Expansão", "/admin/draft-expansao", "plus"),
            new("Listas do Pré-Draft", "/admin/pre-draft", "star")
        }, RequiredRole: "Admin", CollapseByDefault: true, Area: AreaAdmin.Draft),
        new("Admin · Álbum", new List<MenuItem>
        {
            new("Lançar o Álbum", "/admin/album", "images"),
            new("Dar Pacotes", "/admin/album/pacotes", "package"),
            new("Figurinhas sem Foto", "/admin/album/sem-foto", "camera"),
            new("Páginas Especiais", "/admin/album/especiais", "crown")
        }, RequiredRole: "Admin", CollapseByDefault: true, Area: AreaAdmin.Album),
        new("Admin · Sistema", new List<MenuItem>
        {
            new("Gerenciar Treinadores", "/admin/treinadores", "user", Area: AreaAdmin.Treinadores),
            new("Cadastro de Times", "/teams", "plus", Area: AreaAdmin.Times),
            new("Gerenciar Escalações", "/admin/escalacoes", "users"),
            new("Formações e Posições", "/admin/formacoes", "goal"),
            new("Configurações", "/admin/configuracoes", "settings"),
            new("Abas do Site", "/admin/abas", "eye"),
            new("Velocidade do Site", "/admin/desempenho", "zap"),
            new("Administradores", "/admin/administradores", "key", RequiredRole: "AdminPrincipal")
        }, RequiredRole: "Admin", CollapseByDefault: true, Area: AreaAdmin.Sistema)
    };

    private static readonly Dictionary<string, PageDefinition> PageDefinitions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/"] = new PageDefinition
        {
            Route = "/",
            Title = "Central CBFV",
            Subtitle = "Destaques, notícias e atalhos da liga",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início")
            }
        },
        ["/home"] = new PageDefinition
        {
            Route = "/home",
            Title = "Central CBFV",
            Subtitle = "Destaques, notícias e atalhos da liga",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início")
            }
        },
        ["/times/elencos"] = CreateDefinition("Elencos", "Times", "/times/elencos"),
        ["/teams"] = CreateDefinition("Cadastro de Times", "Times", "/teams", true),
        ["/teams/edit"] = CreateDefinition("Cadastro de Times", "Times", "/teams", true),
        ["/teams/roster"] = CreateDefinition("Elencos", "Times", "/times/elencos"),
        ["/draft/controle"] = CreateDefinition("Controle do Draft", "Draft", "/draft/controle"),
        ["/draft"] = CreateDefinition("Controle do Draft", "Draft", "/draft/controle"),
        ["/draft/info"] = CreateDefinition("Informações do Draft", "Draft", "/draft/info"),
        ["/drafts/manage"] = CreateDefinition("Informações do Draft", "Draft", "/draft/info"),
        ["/mercado"] = CreateDefinition("Mercado de Transferências", "Mercado", "/mercado"),
        ["/mercado/lista"] = CreateDefinition("Lista de Transferências", "Mercado", "/mercado/lista"),
        ["/mercado/termometro"] = CreateDefinition("Termômetro do Mercado", "Mercado", "/mercado/termometro"),
        ["/mercado/sobe-e-desce"] = CreateDefinition("Sobe e Desce", "Mercado", "/mercado/sobe-e-desce"),
        ["/market"] = CreateDefinition("Mercado de Transferências", "Mercado", "/mercado"),
        ["/players"] = CreateDefinition("Jogadores", "Mercado", "/players"),
        ["/jogadores/comparar"] = CreateDefinition("Comparar Jogadores", "Mercado", "/jogadores/comparar"),
        ["/overall"] = CreateDefinition("Como o overall é calculado", "Mercado", "/overall"),
        ["/mercado/negociacoes"] = CreateDefinition("Negociações", "Admin", "/mercado/negociacoes", true),
        ["/admin/negociacoes"] = CreateDefinition("Negociações", "Admin", "/admin/negociacoes", true),
        ["/mercado/historico"] = CreateDefinition("Histórico de Mercado", "Admin", "/mercado/historico", true),
        ["/market/historico"] = CreateDefinition("Histórico de Mercado", "Admin", "/market/historico", true),
        ["/market/transfers"] = CreateDefinition("Histórico de Transferências", "Mercado", "/market/transfers"),
        ["/times/caixa"] = CreateDefinition("Valor de Elenco", "Times", "/times/caixa"),
        ["/admin/ciclos"] = CreateDefinition("Gerenciar Ciclos", "Admin", "/admin/ciclos", true),
        ["/admin/mercado/ciclos"] = CreateDefinition("Gerenciar Ciclos", "Admin", "/admin/mercado/ciclos", true),
        ["/mercado/ciclos"] = CreateDefinition("Gerenciar Ciclos", "Admin", "/mercado/ciclos", true),
        ["/admin/itens/gerar"] = CreateDefinition("Gerenciar Ciclos", "Admin", "/admin/itens/gerar", true),
        ["/admin/transferencias/historico"] = CreateDefinition("Histórico de Transferências", "Mercado", "/admin/transferencias/historico"),
        ["/admin/mercado/historico"] = CreateDefinition("Histórico de Mercado", "Admin", "/admin/mercado/historico", true),
        ["/premiacao"] = new PageDefinition
        {
            Route = "/premiacao",
            Title = "Premiação",
            Subtitle = "Prêmios de cada temporada",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Premiação")
            }
        },
        ["/picks"] = new PageDefinition
        {
            Route = "/picks",
            Title = "Picks do Draft",
            Subtitle = "Liga CBFV Retro 2008/09",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Draft", "/draft/controle"),
                new("Picks")
            }
        },
        ["/loteria"] = new PageDefinition
        {
            Route = "/loteria",
            Title = "Loteria do Draft",
            Subtitle = "Sorteio ao vivo das picks",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Draft", "/draft/controle"),
                new("Loteria")
            }
        },
        ["/admin/loteria"] = new PageDefinition
        {
            Route = "/admin/loteria",
            Title = "Rodar a Loteria",
            Subtitle = "Controle do sorteio — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Loteria")
            }
        },
        ["/formato"] = new PageDefinition
        {
            Route = "/formato",
            Title = "Formato da Competição",
            Subtitle = "Liga CBFV Retro 2008/09",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Formato")
            }
        },
        ["/regulamento"] = new PageDefinition
        {
            Route = "/regulamento",
            Title = "Regulamento Oficial",
            Subtitle = "As regras de cada temporada",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Regulamento")
            }
        },
        ["/manual"] = new PageDefinition
        {
            Route = "/manual",
            Title = "Manual do Técnico",
            Subtitle = "Guia para novos técnicos e auxiliares",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Manual do Técnico")
            }
        },
        ["/liga"] = new PageDefinition
        {
            Route = "/liga",
            Title = "Liga",
            Subtitle = "Classificação, Mata-Mata e Estatísticas",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga")
            }
        },
        ["/admin/regulamento"] = new PageDefinition
        {
            Route = "/admin/regulamento",
            Title = "Gerenciar Regulamento",
            Subtitle = "Texto por temporada — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Regulamento")
            }
        },
        ["/anuncios"] = new PageDefinition
        {
            Route = "/anuncios",
            Title = "Novidades do Site",
            Subtitle = "O que mudou no site e nas regras, explicado com exemplos"
        },
        ["/admin/mosaicos"] = new PageDefinition
        {
            Route = "/admin/mosaicos",
            Title = "Mosaico",
            Subtitle = "O vídeo mosaico da rodada (Série B ou Série A) no telão e na Central — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Mosaico")
            }
        },
        ["/admin/artes"] = new PageDefinition
        {
            Route = "/admin/artes",
            Title = "Artes automáticas",
            Subtitle = "Prêmios e contratações viram vídeo no Telegram pelo Artista CBFV — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Artes automáticas")
            }
        },
        ["/associacao"] = new PageDefinition
        {
            Route = "/associacao",
            Title = "Associação de Treinadores",
            Subtitle = "Diretoria, eleição e votação da categoria",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Clubes e Jogadores"),
                new("Associação de Treinadores")
            }
        },
        ["/admin/associacao"] = new PageDefinition
        {
            Route = "/admin/associacao",
            Title = "Eleição da Associação",
            Subtitle = "Chapas, eleitores, urna e resultado — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Eleição da Associação")
            }
        },
        ["/admin/chat"] = new PageDefinition
        {
            Route = "/admin/chat",
            Title = "Chat de Dúvidas",
            Subtitle = "Fila, respostas guardadas e perguntas do balão — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Chat de Dúvidas")
            }
        },
        ["/admin/anuncios"] = new PageDefinition
        {
            Route = "/admin/anuncios",
            Title = "Anúncios",
            Subtitle = "Textos das novidades para o grupo e a explicação de cada regra — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Anúncios")
            }
        },
        ["/admin/premiacao"] = new PageDefinition
        {
            Route = "/admin/premiacao",
            Title = "Gerenciar Premiação",
            Subtitle = "Valores por temporada e pagamento no caixa — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Premiação")
            }
        },
        ["/liga/edicoes"] = new PageDefinition
        {
            Route = "/liga/edicoes",
            Title = "Edições",
            Subtitle = "Todas as temporadas e competições",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga", "/liga"),
                new("Edições")
            }
        },
        ["/liga/historico"] = new PageDefinition
        {
            Route = "/liga/historico",
            Title = "Histórico",
            Subtitle = "Artilheiros, goleiros, duplas e carrascos",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga", "/liga"),
                new("Histórico")
            }
        },
        ["/liga/classificacao"] = new PageDefinition
        {
            Route = "/liga/classificacao",
            Title = "Classificação",
            Subtitle = "Tabela de Classificação",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga"),
                new("Classificação")
            }
        },
        ["/liga/mata-mata"] = new PageDefinition
        {
            Route = "/liga/mata-mata",
            Title = "Mata-Mata",
            Subtitle = "Chaveamento da Fase Final",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga"),
                new("Mata-Mata")
            }
        },
        ["/admin/liga"] = new PageDefinition
        {
            Route = "/admin/liga",
            Title = "Gerenciar Liga",
            Subtitle = "Administração da Liga",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Liga")
            }
        },
        ["/liga/reta-final"] = new PageDefinition
        {
            Route = "/liga/reta-final",
            Title = "Reta final",
            Subtitle = "Quem ainda pode o quê",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga", "/liga"),
                new("Reta final")
            }
        },
        ["/liga/simulacao"] = new PageDefinition
        {
            Route = "/liga/simulacao",
            Title = "Simulação",
            Subtitle = "Cenários de classificação",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga", "/liga"),
                new("Simulação")
            }
        },
        ["/draft/protecao"] = CreateDefinition("Jogadores Protegidos", "Draft", "/draft/protecao"),
        ["/draft/automatico"] = CreateDefinition("Escolha Automática", "Draft", "/draft/automatico"),
        ["/copa/sorteio"] = new PageDefinition
        {
            Route = "/copa/sorteio",
            Title = "Sorteio da Copa",
            Subtitle = "Potes e grupos, ao vivo",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga", "/liga"),
                new("Sorteio da Copa")
            }
        },
        ["/admin/temporada"] = new PageDefinition
        {
            Route = "/admin/temporada",
            Title = "Virada de Temporada",
            Subtitle = "Playoff de acesso e próxima temporada — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Virada de Temporada")
            }
        },
        ["/admin/draft-expansao"] = new PageDefinition
        {
            Route = "/admin/draft-expansao",
            Title = "Draft de Expansão",
            Subtitle = "Proteções, escolhas e compensações — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Draft de Expansão")
            }
        },
        ["/admin/formacoes"] = new PageDefinition
        {
            Route = "/admin/formacoes",
            Title = "Formações e Posições",
            Subtitle = "As formações da escalação e quem pode jogar em cada lugar — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Formações e Posições")
            }
        },
        ["/admin/abas"] = new PageDefinition
        {
            Route = "/admin/abas",
            Title = "Abas do Site",
            Subtitle = "Quais páginas aparecem no menu para o pessoal — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Abas do Site")
            }
        },
        ["/admin/desempenho"] = new PageDefinition
        {
            Route = "/admin/desempenho",
            Title = "Velocidade do Site",
            Subtitle = "Quanto o site demora no aparelho de quem usa — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Velocidade do Site")
            }
        },
        ["/admin/venda-rapida"] = new PageDefinition
        {
            Route = "/admin/venda-rapida",
            Title = "Evolução na Venda Rápida",
            Subtitle = "Quanto sobe o overall de cada jogador vendido na venda rápida — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Evolução na Venda Rápida")
            }
        },
        ["/admin/configuracoes"] = new PageDefinition
        {
            Route = "/admin/configuracoes",
            Title = "Configurações",
            Subtitle = "Ajustes do sistema — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Configurações")
            }
        },
        ["/admin/resultados-pendentes"] = new PageDefinition
        {
            Route = "/admin/resultados-pendentes",
            Title = "Resultados Pendentes",
            Subtitle = "Resultados do PES esperando você liberar",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Resultados pendentes")
            }
        },
        ["/admin/resumo-rodada"] = new PageDefinition
        {
            Route = "/admin/resumo-rodada",
            Title = "Resumo da Rodada",
            Subtitle = "O texto pronto para colar no grupo",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Resumo da rodada")
            }
        },
        ["/admin/stats-temporada"] = new PageDefinition
        {
            Route = "/admin/stats-temporada",
            Title = "Stats da Temporada",
            Subtitle = "Top 3 de gols, assistências, clean sheets e nota para o grupo, e os prêmios de estatística (dinheiro + over)",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Stats da temporada")
            }
        },
        ["/bolao"] = new PageDefinition
        {
            Route = "/bolao",
            Title = "Bolão da rodada",
            Subtitle = "Chute os placares antes da bola rolar",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga"),
                new("Bolão")
            }
        },
        ["/premios"] = new PageDefinition
        {
            Route = "/premios",
            Title = "Prêmios da Temporada",
            Subtitle = "MVP, ROY, MIP, DPOY, GKOY e COTY — eleitos pela liga",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Competições"),
                new("Prêmios da Temporada")
            }
        },
        ["/admin/premios"] = new PageDefinition
        {
            Route = "/admin/premios",
            Title = "Prêmios da Temporada",
            Subtitle = "Finalistas, votação, vencedores e o +1 over — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Prêmios da Temporada")
            }
        },
        ["/bolao/ranking"] = new PageDefinition
        {
            Route = "/bolao/ranking",
            Title = "Ranking do bolão",
            Subtitle = "Quem chuta melhor a rodada da CBFV",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga"),
                new("Bolão", "/bolao"),
                new("Ranking")
            }
        },
        ["/treinadores"] = new PageDefinition
        {
            Route = "/treinadores",
            Title = "Treinadores",
            Subtitle = "Quem comanda cada clube da liga",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga"),
                new("Treinadores")
            }
        },
        ["/admin/log-acoes"] = new PageDefinition
        {
            Route = "/admin/log-acoes",
            Title = "Log de Ações",
            Subtitle = "O que a organização fez no mercado",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Log de ações")
            }
        },
        ["/admin/administradores"] = new PageDefinition
        {
            Route = "/admin/administradores",
            Title = "Administradores",
            Subtitle = "Quem manda na liga — só o administrador principal vê esta página",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Administradores")
            }
        },
        ["/admin/treinadores"] = new PageDefinition
        {
            Route = "/admin/treinadores",
            Title = "Gerenciar Treinadores",
            Subtitle = "Cadastro das pessoas da liga e das passagens pelos clubes",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Treinadores")
            }
        },
        ["/hall-of-fame"] = new PageDefinition
        {
            Route = "/hall-of-fame",
            Title = "Hall da Fama",
            Subtitle = "Os campeões de todas as competições",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga"),
                new("Hall da Fama")
            }
        },
        ["/liga/recordes"] = new PageDefinition
        {
            Route = "/liga/recordes",
            Title = "Recordes",
            Subtitle = "Todas as temporadas, atualizado a cada jogo",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga"),
                new("Recordes")
            }
        },
        ["/minha-area"] = new PageDefinition
        {
            Route = "/minha-area",
            Title = "Minha Área",
            Subtitle = "Tudo do seu time num lugar só",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Minha Área")
            }
        },
        ["/plantao"] = new PageDefinition
        {
            Route = "/plantao",
            Title = "Plantão CBFV",
            Subtitle = "Tudo o que acontece na liga, atualizado sozinho",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Plantão CBFV")
            }
        },
        ["/ranking-clubes"] = new PageDefinition
        {
            Route = "/ranking-clubes",
            Title = "Ranking de Clubes",
            Subtitle = "Todas as temporadas, atualizado a cada jogo",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga"),
                new("Ranking de Clubes")
            }
        },
        ["/virada"] = new PageDefinition
        {
            Route = "/virada",
            Title = "Virada de Temporada",
            Subtitle = "Quem subiu, quem caiu e quem pendurou as chuteiras",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Clubes e Jogadores"),
                new("Virada de Temporada")
            }
        },
        ["/diretoria"] = new PageDefinition
        {
            Route = "/diretoria",
            Title = "Diretoria",
            Subtitle = "Meta da temporada e confiança no técnico de cada clube",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga"),
                new("Diretoria")
            }
        },
        ["/admin/jogos-anotados"] = new PageDefinition
        {
            Route = "/admin/jogos-anotados",
            Title = "Jogos Anotados",
            Subtitle = "Jogos das temporadas antes do contador, anotados à mão — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Jogos Anotados")
            }
        },
        ["/coletiva"] = new PageDefinition
        {
            Route = "/coletiva",
            Title = "Entrevista Coletiva",
            Subtitle = "O que os treinadores disseram depois do jogo",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Clubes e Jogadores"),
                new("Entrevista Coletiva")
            }
        },
        ["/admin/coletiva"] = new PageDefinition
        {
            Route = "/admin/coletiva",
            Title = "Entrevista Coletiva",
            Subtitle = "Perguntas da imprensa e respostas — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Entrevista Coletiva")
            }
        },
        ["/classicos"] = new PageDefinition
        {
            Route = "/classicos",
            Title = "Clássicos",
            Subtitle = "Os treinadores rivais e o retrospecto de cada duelo",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Clubes e Jogadores"),
                new("Clássicos")
            }
        },
        ["/idolos"] = new PageDefinition
        {
            Route = "/idolos",
            Title = "Ídolos dos Clubes",
            Subtitle = "Quem fez história em cada clube",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Clubes e Jogadores"),
                new("Ídolos dos Clubes")
            }
        },
        ["/academias"] = new PageDefinition
        {
            Route = "/academias",
            Title = "Academias",
            Subtitle = "CBFV Academy System: as 10 academias, quem administra e os leilões de concessão",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Academias"),
                new("Academias e Leilões")
            }
        },
        ["/minha-academia"] = new PageDefinition
        {
            Route = "/minha-academia",
            Title = "Minha Academia",
            Subtitle = "Elenco, escalação do time da base, departamentos, scout e caixa — só para os donos",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Academias", "/academias"),
                new("Minha Academia")
            }
        },
        ["/admin/academias"] = new PageDefinition
        {
            Route = "/admin/academias",
            Title = "Academias",
            Subtitle = "Cadastro, atletas, influência e leilão de concessão — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Academias")
            }
        },
        ["/admin/academias/pd"] = new PageDefinition
        {
            Route = "/admin/academias/pd",
            Title = "PD das Academias",
            Subtitle = "Pontos de desenvolvimento da temporada: conta, distribuição nos atributos e potencial — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Academias", "/admin/academias"),
                new("PD")
            }
        },
        ["/academias/sorteio"] = new PageDefinition
        {
            Route = "/academias/sorteio",
            Title = "Sorteio das Academias",
            Subtitle = "Diamantes, ouro, prata e bronze: para qual academia vai cada atleta, ao vivo",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Academias", "/academias"),
                new("Sorteio")
            }
        },
        ["/admin/academias/sorteio"] = new PageDefinition
        {
            Route = "/admin/academias/sorteio",
            Title = "Sorteio das Academias",
            Subtitle = "Ranking dos atletas, cotas por categoria e o sorteio ao vivo — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Academias", "/admin/academias"),
                new("Sorteio")
            }
        },
        ["/admin/classicos"] = new PageDefinition
        {
            Route = "/admin/classicos",
            Title = "Clássicos",
            Subtitle = "Treinadores rivais e o prêmio do clássico — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Clássicos")
            }
        },
        ["/admin/treinos"] = new PageDefinition
        {
            Route = "/admin/treinos",
            Title = "Treino da Semana",
            Subtitle = "Quem montou o treino, quem falta e o que subiu — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Treino da Semana")
            }
        },
        ["/admin/diretoria"] = new PageDefinition
        {
            Route = "/admin/diretoria",
            Title = "Metas da Diretoria",
            Subtitle = "Gerar e ajustar metas e pagar o bônus — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Diretoria")
            }
        },
        ["/power-ranking"] = new PageDefinition
        {
            Route = "/power-ranking",
            Title = "Power Ranking",
            Subtitle = "Quem está mais forte agora: elenco, rating e forma",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Liga"),
                new("Power Ranking")
            }
        },
        ["/album"] = new PageDefinition
        {
            Route = "/album",
            Title = "Álbum de Figurinhas",
            Subtitle = "Abra pacotes, cole e complete as páginas dos clubes"
        },
        ["/album/trocas"] = new PageDefinition
        {
            Route = "/album/trocas",
            Title = "Trocas",
            Subtitle = "Repetidas por figurinhas que faltam"
        },
        ["/album/colecionadores"] = new PageDefinition
        {
            Route = "/album/colecionadores",
            Title = "Colecionadores",
            Subtitle = "Quem está mais perto de completar o álbum"
        },
        ["/admin/album"] = new PageDefinition
        {
            Route = "/admin/album",
            Title = "Lançar o Álbum",
            Subtitle = "Álbum de figurinhas da temporada e as lendárias — Admin"
        },
        ["/admin/album/pacotes"] = new PageDefinition
        {
            Route = "/admin/album/pacotes",
            Title = "Dar Pacotes",
            Subtitle = "Pacotes do álbum para testes e premiação — Admin"
        },
        ["/admin/album/sem-foto"] = new PageDefinition
        {
            Route = "/admin/album/sem-foto",
            Title = "Figurinhas sem Foto",
            Subtitle = "Jogadores do álbum que ainda saem com a silhueta — Admin"
        },
        ["/admin/album/especiais"] = new PageDefinition
        {
            Route = "/admin/album/especiais",
            Title = "Páginas Especiais",
            Subtitle = "Organização, Campeões da Liga e da Copa e Lendários, com a arte de cada figurinha — Admin"
        },
        ["/admin/hall-of-fame"] = new PageDefinition
        {
            Route = "/admin/hall-of-fame",
            Title = "Gerenciar Hall da Fama",
            Subtitle = "Administração dos campeões — Admin",
            Breadcrumbs = new List<BreadcrumbSegment>
            {
                new("Início", "/home"),
                new("Admin"),
                new("Hall da Fama")
            }
        }
    };

    /// <param name="sorteioDaCopaNoAr">A tela do sorteio da Copa só entra no menu enquanto há um sorteio no ar.</param>
    public IReadOnlyList<MenuGroup> BuildMenu(bool isAdmin, bool isPrincipal = false, bool sorteioDaCopaNoAr = false,
        IReadOnlyList<AreaAdmin>? areas = null)
    {
        var groups = new List<MenuGroup>();

        foreach (var group in MenuDefinition)
        {
            // Administrador restrito: o grupo da área dele inteiro, ou só os itens soltos liberados pela área.
            if (!IsRoleAllowed(group.RequiredRole, isAdmin, isPrincipal)
                && !group.Items.Any(i => LiberadoPelaArea(i.Href, areas)))
            {
                continue;
            }

            // Item escondido em /admin/abas: some para todo mundo; o admin continua vendo, marcado.
            var filteredItems = group.Items
                .Where(item => IsRoleAllowed(item.RequiredRole ?? group.RequiredRole, isAdmin, isPrincipal)
                    || LiberadoPelaArea(item.Href, areas))
                .Where(item => sorteioDaCopaNoAr || item.Href != "/copa/sorteio")
                .Where(item => isAdmin || !EstaEscondida(item.Href))
                .Select(item => EstaEscondida(item.Href) ? item with { Escondida = true } : item)
                .ToList();

            if (filteredItems.Count == 0)
            {
                continue;
            }

            groups.Add(new MenuGroup(group.Title, filteredItems, group.RequiredRole, group.CollapseByDefault));
        }

        return groups;
    }

    private static bool LiberadoPelaArea(string rota, IReadOnlyList<AreaAdmin>? areas) =>
        areas is { Count: > 0 } && AreasDaRota(rota).Any(areas.Contains);

    /// <summary>
    /// As áreas de administrador restrito que abrem esta página: a do grupo do menu onde ela (ou a página "mãe"
    /// dela) está. Vazio: só acesso total. A lista de figurinhas sem foto serve também a quem cuida das fotos.
    /// </summary>
    public static IEnumerable<AreaAdmin> AreasDaRota(string rota)
    {
        var grupo = MenuDefinition
            .Where(g => g.RequiredRole is not null)
            .SelectMany(g => g.Items.Select(i => (Area: i.RequiredRole is null ? i.Area ?? g.Area : null, i.Href)))
            .Where(x => rota.Equals(x.Href, StringComparison.OrdinalIgnoreCase)
                || rota.StartsWith(x.Href + "/", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.Href.Length)
            .FirstOrDefault();
        if (grupo.Area is AreaAdmin area) yield return area;
        if (rota.Equals(PaginaDasFotos, StringComparison.OrdinalIgnoreCase)) yield return AreaAdmin.Fotos;
        if (HistoricosDoMercado.Contains(rota)) yield return AreaAdmin.Mercado;
    }

    private const string PaginaDasFotos = "/admin/album/sem-foto";

    // Páginas só de admin que não estão num grupo "Admin" do menu.
    private static readonly HashSet<string> HistoricosDoMercado = new(StringComparer.OrdinalIgnoreCase)
    {
        "/admin/mercado/historico", "/mercado/historico"
    };

    /// <summary>O item do menu com esse endereço foi escondido em /admin/abas.</summary>
    public bool EstaEscondida(string? href) => !NuncaEscondidas.Contains(href ?? "") && _escondidas.Escondida(href);

    /// <summary>
    /// Os grupos e itens do menu que o público vê (sem os de admin), para a tela /admin/abas escolher quais
    /// esconder. A Central fica de fora: é a página inicial.
    /// </summary>
    public IReadOnlyList<MenuGroup> ItensQuePodemSerEscondidos() =>
        MenuDefinition
            .Where(g => string.IsNullOrWhiteSpace(g.RequiredRole))
            .Select(g => g with
            {
                Items = g.Items
                    .Where(i => string.IsNullOrWhiteSpace(i.RequiredRole) && !NuncaEscondidas.Contains(i.Href))
                    .ToList()
            })
            .Where(g => g.Items.Count > 0)
            .ToList();

    public PageDefinition? GetPageDefinition(string? route)
    {
        if (string.IsNullOrWhiteSpace(route))
        {
            return null;
        }

        if (!route.StartsWith('/'))
        {
            route = "/" + route;
        }

        PageDefinitions.TryGetValue(route, out var definition);

        // Página do menu: o caminho segue o grupo do menu e, sem definição própria, o título vem do item.
        var doMenu = MenuDefinition
            .SelectMany(g => g.Items.Select(i => (Grupo: g.Title, Item: i)))
            .FirstOrDefault(x => string.Equals(x.Item.Href, route, StringComparison.OrdinalIgnoreCase));
        if (doMenu.Item is null)
        {
            return definition;
        }

        var titulo = string.IsNullOrWhiteSpace(definition?.Title) ? doMenu.Item.Title : definition.Title;
        return new PageDefinition
        {
            Route = route,
            Title = titulo,
            Subtitle = definition?.Subtitle,
            Breadcrumbs = route.Equals("/home", StringComparison.OrdinalIgnoreCase)
                ? new List<BreadcrumbSegment> { new("Início") }
                : new List<BreadcrumbSegment> { new("Início", "/home"), new(doMenu.Grupo), new(titulo) }
        };
    }

    /// <summary>
    /// Título e descrição da prévia do link de uma rota (WhatsApp etc.): a definição da página ou, sem
    /// ela, o item do menu com esse endereço. Nulo quando a rota não é conhecida.
    /// </summary>
    public (string Titulo, string? Descricao)? DescreverRota(string? route)
    {
        var definicao = GetPageDefinition(route);
        return definicao is null || string.IsNullOrWhiteSpace(definicao.Title)
            ? null
            : (definicao.Title, definicao.Subtitle);
    }

    // Ícone das páginas que não estão no menu (detalhe de time, de jogador...), pelo começo do endereço.
    private static readonly (string Prefixo, string Icone)[] IconesForaDoMenu =
    {
        ("/teams/details/", "shield"),
        ("/teams/", "users"),
        ("/times/", "users"),
        ("/players/", "user"),
        ("/academias/", "sprout"),
        ("/treinadores/", "briefcase"),
        ("/market", "gavel"),
        ("/mercado", "gavel"),
        ("/admin/", "settings")
    };

    /// <summary>Nome da aba de página que não tem nome em lugar nenhum (a aba troca pelo título do cabeçalho, se vier).</summary>
    public const string TituloSemNome = "Página";

    /// <summary>
    /// Nome e ícone da aba de uma página: o item do menu com esse endereço (o título vem da definição da
    /// página quando ela tem); fora do menu, a definição da página e o ícone do item "pai" no endereço.
    /// <c>DoMenu</c> diz se o nome é o do menu; senão a aba aceita o título que a própria página põe.
    /// </summary>
    public (string Titulo, string Icone, bool DoMenu) DescreverAba(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho) || caminho == "/") caminho = "/home";
        if (!caminho.StartsWith('/')) caminho = "/" + caminho;

        var itens = MenuDefinition.SelectMany(g => g.Items).ToList();
        var definicao = GetPageDefinition(caminho);
        var doMenu = itens.FirstOrDefault(i => string.Equals(i.Href, caminho, StringComparison.OrdinalIgnoreCase));
        if (doMenu is not null)
        {
            return (string.IsNullOrWhiteSpace(definicao?.Title) ? doMenu.Title : definicao.Title, doMenu.Icon, true);
        }

        var icone = IconesForaDoMenu.FirstOrDefault(p => caminho.StartsWith(p.Prefixo, StringComparison.OrdinalIgnoreCase)).Icone
                    ?? itens.Where(i => caminho.StartsWith(i.Href.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(i => i.Href.Length)
                        .FirstOrDefault()?.Icon
                    ?? "file-text";
        return (string.IsNullOrWhiteSpace(definicao?.Title) ? TituloSemNome : definicao.Title, icone, false);
    }

    public bool HasRoute(string route)
    {
        if (string.IsNullOrWhiteSpace(route))
        {
            return false;
        }

        if (!route.StartsWith('/'))
        {
            route = "/" + route;
        }

        return PageDefinitions.ContainsKey(route);
    }

    private static bool IsRoleAllowed(string? requiredRole, bool isAdmin, bool isPrincipal)
    {
        if (string.IsNullOrWhiteSpace(requiredRole))
        {
            return true;
        }

        if (requiredRole.Equals("AdminPrincipal", StringComparison.OrdinalIgnoreCase))
        {
            return isPrincipal;
        }

        return requiredRole.Equals("Admin", StringComparison.OrdinalIgnoreCase) && isAdmin;
    }

    private static PageDefinition CreateDefinition(string title, string section, string route, bool admin = false)
    {
        var breadcrumbs = new List<BreadcrumbSegment>
        {
            new("Início", "/home"),
            new(section, GetSectionRoute(section, admin))
        };

        breadcrumbs.Add(new BreadcrumbSegment(title));

        return new PageDefinition
        {
            Route = route,
            Title = title,
            Breadcrumbs = breadcrumbs
        };
    }

    private static string? GetSectionRoute(string section, bool admin)
    {
        return section switch
        {
            "Times" => "/times/elencos",
            "Draft" => "/draft/controle",
            "Mercado" => "/mercado",
            "Admin" when admin => "/admin/ciclos",
            "Admin" => "/home",
            _ => null
        };
    }
}
