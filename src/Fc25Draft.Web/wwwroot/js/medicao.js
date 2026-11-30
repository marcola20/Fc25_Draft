// Velocidade do site medida no navegador de quem usa (tela /admin/desempenho). Sem biblioteca e sem serviço de fora:
// os números vão em lote para /medicao quando a pessoa sai ou esconde a aba. Não manda quem é, IP nem navegador:
// só a página (sem números/códigos), o tipo de aparelho e a rede.
//
// Métricas: TTFB, FCP, LCP, CLS e INP (as do Google, metas "bom": LCP ≤ 2,5 s, INP ≤ 200 ms, CLS ≤ 0,1)
// e duas do Blazor: PRONTA (abriu o site até sumir o esqueleto, com a conexão já de pé) e TELA (troca de tela
// dentro do site até sumir o esqueleto). No Blazor Server o INP só mede o lado do navegador: a ida ao servidor
// depois do toque aparece na TELA.
(function () {
    'use strict';
    if (!('PerformanceObserver' in window) || !navigator.sendBeacon || !window.performance) return;

    var fila = [];
    var paginaInicial = location.pathname;
    var celular = window.matchMedia('(pointer: coarse)').matches && Math.min(screen.width, screen.height) < 768;
    var rede = navigator.connection && navigator.connection.effectiveType || null;

    function guardar(nome, valor, pagina) {
        if (typeof valor !== 'number' || !isFinite(valor) || valor < 0) return;
        fila.push({ p: pagina || paginaInicial, n: nome, v: nome === 'CLS' ? Math.round(valor * 10000) / 10000 : Math.round(valor) });
        if (fila.length >= 25) enviar();
    }

    function enviar() {
        if (fila.length === 0) return;
        var lote = fila.splice(0, 30);
        try {
            navigator.sendBeacon('medicao', new Blob([JSON.stringify({ a: celular ? 'celular' : 'computador', r: rede, m: lote })],
                { type: 'application/json' }));
        } catch (e) { /* sem medição, sem problema */ }
    }

    function observar(tipo, aoReceber, extra) {
        try {
            var po = new PerformanceObserver(function (lista) { lista.getEntries().forEach(aoReceber); });
            po.observe(Object.assign({ type: tipo, buffered: true }, extra || {}));
            return po;
        } catch (e) { return null; }
    }

    // ---- Carga inicial: TTFB, FCP, LCP ----
    var nav = performance.getEntriesByType && performance.getEntriesByType('navigation')[0];
    // Aba aberta em segundo plano mede tempo de espera, não de carga: fica de fora.
    var abriuVisivel = document.visibilityState === 'visible';
    if (nav && abriuVisivel && nav.responseStart > 0) guardar('TTFB', nav.responseStart - (nav.activationStart || 0));

    if (abriuVisivel) {
        observar('paint', function (e) { if (e.name === 'first-contentful-paint') guardar('FCP', e.startTime); });
    }

    var lcp = 0, lcpFechado = !abriuVisivel;
    var poLcp = observar('largest-contentful-paint', function (e) { lcp = e.renderTime || e.loadTime || e.startTime; });
    function fecharLcp() {
        if (lcpFechado) return;
        lcpFechado = true;
        if (poLcp) { poLcp.takeRecords().forEach(function (e) { lcp = e.renderTime || e.loadTime || e.startTime; }); poLcp.disconnect(); }
        if (lcp > 0) guardar('LCP', lcp);
    }
    // O LCP vale até o primeiro toque/tecla (depois disso o navegador para de trocar o maior elemento).
    ['keydown', 'pointerdown'].forEach(function (t) { addEventListener(t, fecharLcp, { once: true, capture: true }); });

    // ---- CLS: a pior janela de mudanças de layout (até 5 s, com pausas < 1 s), da página inteira ----
    var cls = 0, janela = 0, inicioJanela = 0, ultimaMudanca = 0;
    observar('layout-shift', function (e) {
        if (e.hadRecentInput) return;
        if (janela > 0 && (e.startTime - ultimaMudanca > 1000 || e.startTime - inicioJanela > 5000)) janela = 0;
        if (janela === 0) inicioJanela = e.startTime;
        janela += e.value;
        ultimaMudanca = e.startTime;
        if (janela > cls) cls = janela;
    });

    // ---- INP: a interação mais demorada (toque/tecla até a tela se redesenhar), por página ----
    var piorInteracao = {}; // página → ms
    observar('event', function (e) {
        if (!e.interactionId) return;
        var p = location.pathname;
        if (!piorInteracao[p] || e.duration > piorInteracao[p]) piorInteracao[p] = e.duration;
    }, { durationThreshold: 40 });
    observar('first-input', function (e) {
        var p = location.pathname;
        if (!piorInteracao[p] || e.duration > piorInteracao[p]) piorInteracao[p] = e.duration;
    });

    // ---- Esqueleto: PRONTA (carga inicial) e TELA (troca de tela) ----
    // Carregando = esqueleto na tela ou spinner visível (algumas telas do admin ainda usam spinner).
    function temEsqueleto() {
        if (document.querySelector('.esqueleto')) return true;
        var spinners = document.querySelectorAll('.spinner-border');
        for (var i = 0; i < spinners.length; i++) if (spinners[i].offsetParent) return true;
        return false;
    }

    // Espera o esqueleto sumir; aoFim(ms desde "inicio") só se a aba ficou visível o tempo todo.
    function esperarSemEsqueleto(inicio, aoFim) {
        var acabou = false, escondeu = false;
        function seEscondeu() { if (document.visibilityState === 'hidden') escondeu = true; }
        document.addEventListener('visibilitychange', seEscondeu);
        var mo = new MutationObserver(conferir);
        function terminar(registrar) {
            if (acabou) return;
            acabou = true;
            mo.disconnect();
            clearTimeout(limite);
            document.removeEventListener('visibilitychange', seEscondeu);
            if (registrar && !escondeu) aoFim(performance.now() - inicio);
        }
        function conferir() { if (!temEsqueleto()) terminar(true); }
        var limite = setTimeout(function () { terminar(false); }, 30000);
        mo.observe(document.body, { childList: true, subtree: true });
        conferir();
    }

    var interativo = false;
    // Chamado pelo AppLayout no primeiro desenho com a conexão do Blazor de pé.
    window.cbfvMedicao = {
        interativo: function () {
            if (interativo) return;
            interativo = true;
            if (!abriuVisivel || location.pathname !== paginaInicial) return;
            esperarSemEsqueleto(0, function (ms) { guardar('PRONTA', ms); });
        }
    };

    // Troca de tela dentro do site: o Blazor usa history.pushState. Só conta quando aparece esqueleto
    // (a tela foi buscar dados); a aba que já estava aberta volta na hora e não entra.
    var pushOriginal = history.pushState;
    history.pushState = function () {
        var r = pushOriginal.apply(this, arguments);
        aoTrocarDeTela();
        return r;
    };
    addEventListener('popstate', aoTrocarDeTela);

    var trocaAtual = 0;
    function aoTrocarDeTela() {
        if (!interativo || document.visibilityState !== 'visible') return;
        var minha = ++trocaAtual;
        var inicio = performance.now();
        var pagina = location.pathname;
        var apareceu = false;
        var mo = new MutationObserver(function () {
            if (temEsqueleto()) { apareceu = true; parar(); }
        });
        // O esqueleto aparece depois da ida e volta ao servidor; 3 s sem ele = a tela veio pronta.
        var limite = setTimeout(parar, 3000);
        function parar() {
            mo.disconnect();
            clearTimeout(limite);
            if (!apareceu || minha !== trocaAtual) return;
            esperarSemEsqueleto(inicio, function (ms) { if (minha === trocaAtual) guardar('TELA', ms, pagina); });
        }
        mo.observe(document.body, { childList: true, subtree: true });
        if (temEsqueleto()) { apareceu = true; parar(); }
    }

    // ---- Saída: fecha o que falta e manda ----
    var clsMandado = false;
    function aoEsconder() {
        fecharLcp();
        if (!clsMandado && abriuVisivel) { clsMandado = true; guardar('CLS', cls); }
        Object.keys(piorInteracao).forEach(function (p) { guardar('INP', piorInteracao[p], p); });
        piorInteracao = {};
        enviar();
    }
    document.addEventListener('visibilitychange', function () { if (document.visibilityState === 'hidden') aoEsconder(); });
    addEventListener('pagehide', aoEsconder);
})();
