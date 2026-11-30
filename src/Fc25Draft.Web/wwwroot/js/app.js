window.fc25Auth = {
    getToken: () => {
        try {
            return window.localStorage.getItem('fc25-admin-token');
        } catch {
            return null;
        }
    },
    setToken: (token) => {
        try {
            window.localStorage.setItem('fc25-admin-token', token);
        } catch {
            // ignorado
        }
    },
    clearToken: () => {
        try {
            window.localStorage.removeItem('fc25-admin-token');
        } catch {
            // ignorado
        }
    }
};

window.fc25Team = {
    getToken: () => {
        try {
            return window.localStorage.getItem('fc25-team-token');
        } catch {
            return null;
        }
    },
    setToken: (token) => {
        try {
            window.localStorage.setItem('fc25-team-token', token);
        } catch {
            // ignorado
        }
    },
    clearToken: () => {
        try {
            window.localStorage.removeItem('fc25-team-token');
        } catch {
            // ignorado
        }
    }
};

window.fc25Share = {
    openWhatsapp: function (shareUrl, groupLink, message) {
        try {
            if (shareUrl) {
                const shareWindow = window.open(shareUrl, '_blank');
                if (shareWindow) {
                    return 'share';
                }
            }

            if (groupLink) {
                window.open(groupLink, '_blank');
                if (navigator.clipboard && typeof navigator.clipboard.writeText === 'function' && message) {
                    navigator.clipboard.writeText(message).catch(() => { /* noop */ });
                }
                return 'fallback';
            }
        } catch {
            // ignorado
        }

        return 'error';
    }
};

/** Copia o texto; se o navegador barrar a área de transferência, tenta pelo jeito antigo. Devolve se deu certo. */
window.fc25Copiar = async function (texto) {
    try {
        await navigator.clipboard.writeText(texto);
        return true;
    } catch {
        // tenta o jeito antigo abaixo
    }

    try {
        const campo = document.createElement('textarea');
        campo.value = texto;
        campo.style.position = 'fixed';
        campo.style.opacity = '0';
        document.body.appendChild(campo);
        campo.select();
        const ok = document.execCommand('copy');
        campo.remove();
        return ok;
    } catch {
        return false;
    }
};

window.fc25Files = {
    saveFileFromBase64: function (fileName, contentType, base64Data) {
        try {
            if (!base64Data) {
                throw new Error('Conteúdo do arquivo ausente.');
            }

            const safeName = (typeof fileName === 'string' && fileName.trim()) ? fileName : 'download.csv';
            const type = (typeof contentType === 'string' && contentType.trim()) ? contentType : 'application/octet-stream';

            const binary = atob(base64Data);
            const length = binary.length;
            const bytes = new Uint8Array(length);

            for (let i = 0; i < length; i++) {
                bytes[i] = binary.charCodeAt(i);
            }

            const blob = new Blob([bytes], { type: type });
            const url = URL.createObjectURL(blob);
            const link = document.createElement('a');
            link.href = url;
            link.download = safeName;
            document.body.appendChild(link);
            link.click();
            document.body.removeChild(link);
            URL.revokeObjectURL(url);
        } catch (error) {
            console.error('Erro ao salvar o arquivo exportado:', error);
            throw error;
        }
    }
};

window.fc25Unsaved = (function () {
    let handler = null;

    function enable(message) {
        if (handler) {
            return;
        }

        handler = function (event) {
            event.preventDefault();
            if (message) {
                event.returnValue = message;
                return message;
            }

            event.returnValue = '';
            return '';
        };

        window.addEventListener('beforeunload', handler);
    }

    function disable() {
        if (!handler) {
            return;
        }

        window.removeEventListener('beforeunload', handler);
        handler = null;
    }

    return {
        enable: enable,
        disable: disable
    };
})();

// Geração e compartilhamento de imagem (tabela / rodada) para WhatsApp e afins.
window.fc25ShareImage = (function () {
    // Promessa que desiste depois de `ms`: sem `erro` segue em frente, com `erro` falha com ele.
    function comPrazo(promise, ms, erro) {
        return new Promise((resolve, reject) => {
            const t = setTimeout(() => erro ? reject(new Error(erro)) : resolve(), ms);
            promise.then(v => { clearTimeout(t); resolve(v); }, e => { clearTimeout(t); reject(e); });
        });
    }

    function waitForImages(el) {
        const imgs = Array.from(el.querySelectorAll('img'));
        const todas = Promise.all(imgs.map(img => {
            // Imagem "lazy" que ainda não apareceu na tela nunca carregaria; e o clone do html2canvas
            // herda o atributo, então ela precisa sair daqui como eager.
            if (img.loading === 'lazy') img.loading = 'eager';
            // complete também vale para imagem que já falhou (aí os eventos não disparam mais).
            if (img.complete) return Promise.resolve();
            return new Promise(resolve => {
                img.addEventListener('load', resolve, { once: true });
                img.addEventListener('error', resolve, { once: true });
            });
        }));
        // Foto lenta não pode segurar o botão para sempre: depois do prazo vai assim mesmo.
        return comPrazo(todas, 6000);
    }

    // O html2canvas ignora object-fit e object-position: a foto em "cover" (figurinha, rosto no campo) saía
    // esticada até encher a caixa, e o escudo em "contain" saía achatado. Na cópia, a imagem vira um <span> do
    // mesmo tamanho com ela de fundo (background-size faz o papel do object-fit).
    function imagensSemEsticar(clonedDoc, clonedEl) {
        const win = clonedDoc.defaultView || window;
        clonedEl.querySelectorAll('img').forEach(function (img) {
            const cs = win.getComputedStyle(img);
            const fit = cs.objectFit;
            if (fit !== 'cover' && fit !== 'contain' && fit !== 'scale-down') return;
            const src = img.currentSrc || img.src;
            if (!src) return;
            const r = img.getBoundingClientRect();
            if (!r.width || !r.height) return;
            const span = clonedDoc.createElement('span');
            // Mesmos atributos (classe e o atributo do CSS isolado do componente) menos os de imagem.
            Array.from(img.attributes).forEach(function (a) {
                if (!/^(src|srcset|sizes|alt|onerror|onload|loading|decoding|width|height|crossorigin)$/i.test(a.name)) {
                    span.setAttribute(a.name, a.value);
                }
            });
            const s = span.style;
            s.setProperty('display', cs.display === 'inline' ? 'inline-block' : cs.display);
            s.setProperty('width', r.width + 'px', 'important');
            s.setProperty('height', r.height + 'px', 'important');
            s.setProperty('border-radius', cs.borderRadius);
            s.setProperty('background-image', 'url("' + src.replace(/"/g, '\\"') + '")');
            s.setProperty('background-size', fit === 'cover' ? 'cover' : 'contain');
            s.setProperty('background-position', cs.objectPosition || '50% 50%');
            s.setProperty('background-repeat', 'no-repeat');
            img.replaceWith(span);
        });
    }

    // Largura fixa (px) do cartão gerado — mantém a imagem no formato "print"
    // legível no WhatsApp, independente da largura da página (evita banner esticado).
    const RENDER_WIDTH = 700;

    // O html2canvas (~200 KB) só serve para gerar a figura: não entra no carregamento da página, que
    // assim conecta o Blazor mais cedo. Vem depois do "load", com o navegador ocioso, ou no primeiro uso.
    let html2canvasCarregando = null;
    function carregarHtml2canvas() {
        if (typeof html2canvas === 'function') return Promise.resolve();
        if (!html2canvasCarregando) {
            html2canvasCarregando = new Promise((resolve, reject) => {
                const s = document.createElement('script');
                s.src = 'js/html2canvas.min.js';
                s.async = true;
                s.onload = () => resolve();
                s.onerror = () => { html2canvasCarregando = null; s.remove(); reject(new Error('html2canvas não carregado.')); };
                document.head.appendChild(s);
            });
        }
        return html2canvasCarregando;
    }

    // A pré-carga espera uns segundos depois do "load": antes disso a banda é da conexão do Blazor e da página.
    window.addEventListener('load', function () {
        setTimeout(function () {
            const quandoOcioso = window.requestIdleCallback || function (f) { return f(); };
            quandoOcioso(function () { carregarHtml2canvas().catch(function () { }); });
        }, 4000);
    });

    async function toBlob(elementId) {
        await comPrazo(carregarHtml2canvas(), 15000, 'html2canvas não carregado.');

        const el = document.getElementById(elementId);
        if (!el) {
            throw new Error('Elemento não encontrado: ' + elementId);
        }

        await waitForImages(el);

        // Fixa a largura do elemento durante a captura para o html2canvas medir
        // o tamanho certo do canvas, depois restaura o layout original.
        const prevWidth = el.style.width;
        const prevMaxWidth = el.style.maxWidth;
        el.style.width = RENDER_WIDTH + 'px';
        el.style.maxWidth = RENDER_WIDTH + 'px';

        try {
            const canvas = await comPrazo(html2canvas(el, {
                backgroundColor: '#ffffff',
                // Alta resolução (nitidez) mesmo em telas sem retina.
                scale: Math.max(2, window.devicePixelRatio || 1),
                useCORS: true,
                logging: false,
                windowWidth: 1200,
                // No WebKit (todo navegador do iPhone) o html2canvas espera TODAS as imagens da cópia
                // da página carregarem, sem prazo. A cópia fica num iframe escondido onde as fotos
                // "lazy" do resto da página (o álbum atrás do modal) nunca carregam: carregamento eterno.
                // Fora do bloco capturado as imagens não aparecem mesmo, então nem entram na cópia.
                ignoreElements: function (node) {
                    return node.tagName === 'IMG' && !el.contains(node);
                },
                onclone: function (clonedDoc) {
                    const clonedEl = clonedDoc.getElementById(elementId);
                    if (!clonedEl) return;
                    // A imagem compartilhada sai sempre no tema claro, mesmo com o site no escuro.
                    clonedDoc.documentElement.setAttribute('data-bs-theme', 'light');
                    clonedEl.style.width = RENDER_WIDTH + 'px';
                    clonedEl.style.maxWidth = RENDER_WIDTH + 'px';
                    clonedEl.style.margin = '0';
                    // Revela elementos que só aparecem na imagem gerada.
                    clonedEl.querySelectorAll('.share-only').forEach(function (e) {
                        e.style.display = '';
                    });
                    clonedEl.classList.add('share-rendering');
                    imagensSemEsticar(clonedDoc, clonedEl);
                }
            }), 25000, 'A geração da imagem demorou demais.');

            return await new Promise(resolve => canvas.toBlob(resolve, 'image/png', 0.95));
        } finally {
            el.style.width = prevWidth;
            el.style.maxWidth = prevMaxWidth;
        }
    }

    // Retorna: 'shared' | 'downloaded' | 'error'
    async function capture(elementId, fileName, text) {
        try {
            const blob = await toBlob(elementId);
            if (!blob) return 'error';

            const safeName = (fileName && fileName.trim()) ? fileName : 'cbfv.png';
            const file = new File([blob], safeName, { type: 'image/png' });

            // Caminho preferido (celular): abre a folha de compartilhamento nativa (WhatsApp etc.)
            // Envia a imagem + o texto JUNTOS. No celular o WhatsApp usa o texto como
            // legenda da foto (fica tudo numa mensagem só). Em alguns apps de desktop o
            // texto pode aparecer separado — limitação do app receptor, não dá para forçar.
            if (navigator.canShare && navigator.canShare({ files: [file] })) {
                const shareData = { files: [file] };
                if (text && text.trim()) {
                    shareData.text = text;
                }
                try {
                    await navigator.share(shareData);
                    return 'shared';
                } catch (err) {
                    // Usuário cancelou a folha de compartilhamento.
                    if (err && err.name === 'AbortError') return 'shared';
                    // Qualquer outro erro cai para o download.
                }
            }

            // Fallback (desktop): baixa o PNG.
            const url = URL.createObjectURL(blob);
            const link = document.createElement('a');
            link.href = url;
            link.download = safeName;
            document.body.appendChild(link);
            link.click();
            document.body.removeChild(link);
            setTimeout(() => URL.revokeObjectURL(url), 1000);
            return 'downloaded';
        } catch (error) {
            console.error('Erro ao gerar imagem de compartilhamento:', error);
            return 'error';
        }
    }

    return { capture: capture };
})();

// Telão do draft: tela cheia (precisa de um clique do usuário, regra do navegador).
window.fc25Telao = {
    telaCheia: function () {
        const el = document.documentElement;
        if (document.fullscreenElement) { document.exitFullscreen(); return; }
        if (el.requestFullscreen) { el.requestFullscreen(); }
    },
    // Chat do telão do jogo: mostra sempre a mensagem mais nova.
    rolarParaFim: function (el) {
        if (el) el.scrollTop = el.scrollHeight;
    }
};

// Notificações no celular (Web Push), usado pelo cartão da Minha Área.
window.cbfvPush = (function () {
    function suportado() {
        return 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
    }

    function chaveEmBytes(base64url) {
        const base64 = (base64url + '='.repeat((4 - base64url.length % 4) % 4)).replace(/-/g, '+').replace(/_/g, '/');
        const bruto = atob(base64);
        return Uint8Array.from(bruto, c => c.charCodeAt(0));
    }

    async function registro() {
        await navigator.serviceWorker.register('sw.js');
        return navigator.serviceWorker.ready;
    }

    // iPhone só recebe notificação com o site instalado na tela inicial.
    function iosSemInstalar() {
        const ios = /iphone|ipad|ipod/i.test(navigator.userAgent);
        const instalado = window.matchMedia('(display-mode: standalone)').matches || navigator.standalone === true;
        return ios && !instalado;
    }

    function aparelho() {
        const ua = navigator.userAgent;
        const so = /android/i.test(ua) ? 'Android' : /iphone|ipad|ipod/i.test(ua) ? 'iPhone' : /windows/i.test(ua) ? 'Windows' : /mac os/i.test(ua) ? 'Mac' : 'Outro';
        const nav = /samsungbrowser/i.test(ua) ? 'Samsung Internet' : /edg\//i.test(ua) ? 'Edge' : /chrome|crios/i.test(ua) ? 'Chrome' : /firefox|fxios/i.test(ua) ? 'Firefox' : /safari/i.test(ua) ? 'Safari' : 'navegador';
        const app = window.matchMedia('(display-mode: standalone)').matches ? ' (app)' : '';
        return so + ' · ' + nav + app;
    }

    return {
        // 'sem-suporte' | 'ios-instalar' | 'negado' | 'desligado' | 'ligado'; endpoint quando ligado.
        estado: async function () {
            if (iosSemInstalar()) return { estado: 'ios-instalar', endpoint: null };
            if (!suportado()) return { estado: 'sem-suporte', endpoint: null };
            if (Notification.permission === 'denied') return { estado: 'negado', endpoint: null };
            const reg = await registro();
            const sub = await reg.pushManager.getSubscription();
            return sub ? { estado: 'ligado', endpoint: sub.endpoint } : { estado: 'desligado', endpoint: null };
        },

        // Pede permissão e assina; devolve a inscrição para o servidor guardar (ou null se a pessoa negou).
        ativar: async function (chavePublica) {
            if (!suportado()) return null;
            const permissao = await Notification.requestPermission();
            if (permissao !== 'granted') return null;
            const reg = await registro();
            let sub = await reg.pushManager.getSubscription();
            if (!sub) {
                sub = await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: chaveEmBytes(chavePublica) });
            }
            const json = sub.toJSON();
            return { endpoint: json.endpoint, p256dh: json.keys.p256dh, auth: json.keys.auth, aparelho: aparelho() };
        },

        // Cancela a assinatura deste aparelho; devolve o endpoint que saiu.
        desativar: async function () {
            if (!suportado()) return null;
            const reg = await registro();
            const sub = await reg.pushManager.getSubscription();
            if (!sub) return null;
            const endpoint = sub.endpoint;
            await sub.unsubscribe();
            return endpoint;
        }
    };
})();

// Foto do jogador (admin) ou do treinador (perfil): em pé, 4:5, até 600×750 — a medida da janela da figurinha.
// Arquivo já em 4:5, de até 600 de largura e até 300 KB, sobe do jeito que veio (a foto editada não é
// recomprimida). Fora isso, recorta para 4:5 (no meio na largura; na altura puxado para cima, onde fica o
// rosto), reduz e comprime: WebP; onde o navegador não gera WebP, PNG para não perder o fundo transparente e,
// se ainda ficar grande, JPEG sobre fundo branco.
window.cbfvFoto = {
    // proporcao: largura ÷ altura (4:5 na foto de jogador; 5:7 na arte inteira da figurinha especial).
    // limiteKb: o mesmo do servidor (300 nas fotos, 400 nas artes).
    ler: async function (inputId, largura, proporcao, limiteKb) {
        largura = largura || 600;
        const LIMITE = (limiteKb || 300) * 1024;
        const PROPORCAO = proporcao || 4 / 5;
        const input = document.getElementById(inputId);
        const arquivo = input && input.files && input.files[0];
        if (!arquivo) return null;

        const url = URL.createObjectURL(arquivo);
        try {
            const img = await new Promise((ok, erro) => {
                const i = new Image();
                i.onload = () => ok(i);
                i.onerror = erro;
                i.src = url;
            });
            const w = img.naturalWidth, h = img.naturalHeight;

            const tiposAceitos = ['image/webp', 'image/png', 'image/jpeg'];
            if (Math.abs(w / h - PROPORCAO) < 0.01 && w <= largura
                && arquivo.size <= LIMITE && tiposAceitos.includes(arquivo.type)) {
                const dados = await new Promise((ok, erro) => {
                    const leitor = new FileReader();
                    leitor.onload = () => ok(leitor.result);
                    leitor.onerror = erro;
                    leitor.readAsDataURL(arquivo);
                });
                return { base64: dados.substring(dados.indexOf(',') + 1), tipo: arquivo.type };
            }

            // Recorte 4:5: sobra na largura sai igual dos dois lados; sobra na altura sai mais de baixo.
            let cw = w, ch = h;
            if (w / h > PROPORCAO) cw = Math.round(h * PROPORCAO);
            else ch = Math.round(w / PROPORCAO);
            const sx = (w - cw) / 2;
            const sy = (h - ch) * 0.25;

            const saidaW = Math.min(largura, cw);
            const saidaH = Math.round(saidaW / PROPORCAO);
            const canvas = document.createElement('canvas');
            canvas.width = saidaW;
            canvas.height = saidaH;
            const ctx = canvas.getContext('2d');
            const desenhar = () => ctx.drawImage(img, sx, sy, cw, ch, 0, 0, saidaW, saidaH);
            desenhar();

            const cabe = dados => dados.length - dados.indexOf(',') - 1 <= LIMITE * 4 / 3;
            const resultado = dados => ({ base64: dados.substring(dados.indexOf(',') + 1), tipo: dados.substring(5, dados.indexOf(';')) });

            for (const qualidade of [0.9, 0.8, 0.7, 0.55, 0.4]) {
                const webp = canvas.toDataURL('image/webp', qualidade);
                if (!webp.startsWith('data:image/webp')) break;
                if (cabe(webp)) return resultado(webp);
            }

            const png = canvas.toDataURL('image/png');
            if (png.startsWith('data:image/png') && cabe(png)) return resultado(png);

            ctx.fillStyle = '#ffffff';
            ctx.fillRect(0, 0, saidaW, saidaH);
            desenhar();
            for (const qualidade of [0.85, 0.7, 0.55, 0.4]) {
                const jpeg = canvas.toDataURL('image/jpeg', qualidade);
                if (cabe(jpeg)) return resultado(jpeg);
            }
            throw new Error('Imagem grande demais mesmo comprimida.');
        } finally {
            URL.revokeObjectURL(url);
            input.value = '';
        }
    }
};

// Álbum de figurinhas: o holográfico das brilhantes e lendárias segue o mouse (a carta inclina e o
// reflexo anda) e, no celular, o giroscópio — só onde o navegador entrega sem pedir permissão (o iPhone
// pede; lá fica o brilho que anda sozinho). Escuta no documento inteiro: vale para qualquer carta que
// aparecer, sem ligar nada por carta.
window.cbfvHolo = (function () {
    const SELETOR = '.carta.r-brilhante, .carta.r-lendaria, .carta.r-tecnico';
    const reduzido = window.matchMedia('(prefers-reduced-motion: reduce)');
    const INCLINACAO = 14; // graus no canto da carta
    let atual = null;
    let ultimo = null;
    let quadro = 0;

    function soltar(el) {
        el.classList.remove('holo-ativo');
        ['--px', '--py', '--rx', '--ry'].forEach(function (p) { el.style.removeProperty(p); });
    }

    function aplicar() {
        quadro = 0;
        const e = ultimo;
        if (!e) return;
        const el = e.target && e.target.closest ? e.target.closest(SELETOR) : null;
        if (atual && atual !== el) { soltar(atual); atual = null; }
        if (!el) return;

        const r = el.getBoundingClientRect();
        const x = (e.clientX - r.left) / r.width;
        const y = (e.clientY - r.top) / r.height;
        if (x < 0 || x > 1 || y < 0 || y > 1) { soltar(el); return; }

        atual = el;
        el.classList.add('holo-ativo');
        el.style.setProperty('--px', (x * 100).toFixed(1));
        el.style.setProperty('--py', (y * 100).toFixed(1));
        if (!reduzido.matches) {
            el.style.setProperty('--rx', ((0.5 - y) * INCLINACAO).toFixed(2) + 'deg');
            el.style.setProperty('--ry', ((x - 0.5) * INCLINACAO).toFixed(2) + 'deg');
        }
    }

    document.addEventListener('pointermove', function (e) {
        if (e.pointerType === 'touch') return;
        ultimo = e;
        if (!quadro) quadro = requestAnimationFrame(aplicar);
    }, { passive: true });

    // Saiu da janela: a carta volta ao lugar.
    document.addEventListener('pointerout', function (e) {
        if (!e.relatedTarget && atual) { soltar(atual); atual = null; }
    });

    const temGiroscopio = 'DeviceOrientationEvent' in window
        && typeof DeviceOrientationEvent.requestPermission !== 'function'
        && window.matchMedia('(pointer: coarse)').matches;

    if (temGiroscopio) {
        const raiz = document.documentElement;
        let base = null;
        let quadroGiro = 0;
        let leitura = null;
        const limite = function (v) { return Math.max(-20, Math.min(20, v)); };

        function aplicarGiro() {
            quadroGiro = 0;
            const e = leitura;
            if (!base) base = { b: e.beta, g: e.gamma };
            // A posição "parada" vai acompanhando devagar o jeito que a pessoa segura o celular.
            base.b += (e.beta - base.b) * 0.02;
            base.g += (e.gamma - base.g) * 0.02;
            const db = limite(e.beta - base.b);
            const dg = limite(e.gamma - base.g);
            raiz.classList.add('holo-giroscopio');
            raiz.style.setProperty('--gpx', (50 + dg * 2.5).toFixed(1));
            raiz.style.setProperty('--gpy', (50 + db * 2.5).toFixed(1));
            if (!reduzido.matches) {
                raiz.style.setProperty('--grx', (-db * 0.4).toFixed(2) + 'deg');
                raiz.style.setProperty('--gry', (dg * 0.4).toFixed(2) + 'deg');
            }
        }

        window.addEventListener('deviceorientation', function (e) {
            if (e.beta == null || e.gamma == null) return;
            leitura = e;
            if (!quadroGiro) quadroGiro = requestAnimationFrame(aplicarGiro);
        }, { passive: true });
    }

    return {
        /** Se o sistema pediu menos movimento (o pacote abre sem animação). */
        movimentoReduzido: function () { return reduzido.matches; }
    };
})();

// Faixa de abas (AbasFaixa.razor): guarda a lista no navegador, mede o que cabe na faixa, passa o
// título que a página põe para o nome da aba e devolve a rolagem de cada aba quando ela volta.
window.cbfvAbas = (function () {
    const chave = 'cbfv-abas';
    const celular = window.matchMedia('(max-width: 992px)');
    const rolagens = new Map(); // id da aba -> { y, elementos: Map(elemento -> [topo, esquerda]) }
    let dotnet = null;
    let faixa = null;
    let observadorTitulo = null;
    let observadorTamanho = null;
    let ativa = null;
    let tituloDaPagina = document.title; // o último que o Blazor pôs
    let tituloNosso = null;              // o que este script pôs (não é da página)
    let foraAntes = '';

    // Troca o texto do <title> sem trocar o nó: o Blazor guarda o nó dele e atualiza por ali
    // (document.title = ... poria um nó novo e as mudanças da página não chegariam mais).
    function porTitulo(t) {
        const el = document.querySelector('head title');
        if (el && el.firstChild && el.firstChild.nodeType === Node.TEXT_NODE) el.firstChild.data = t;
        else document.title = t;
    }

    function elementoDaAba(id) {
        return id == null ? null : document.querySelector('.app-aba-pagina[data-aba="' + id + '"]');
    }

    // Rolagem da página e dos contêineres de dentro dela, enquanto a aba está à mostra.
    function aoRolar(e) {
        const el = elementoDaAba(ativa);
        if (!el || el.hidden) return;
        let r = rolagens.get(ativa);
        if (!r) { r = { y: 0, elementos: new Map() }; rolagens.set(ativa, r); }
        const alvo = e.target;
        if (alvo === document || alvo === document.documentElement || alvo === document.body) {
            r.y = window.scrollY;
        } else if (alvo instanceof Element && el.contains(alvo)) {
            r.elementos.set(alvo, [alvo.scrollTop, alvo.scrollLeft]);
        }
    }

    // O Blazor pôs o título de uma página: vai para o nome da aba dela, e o navegador volta a mostrar o
    // da aba ativa (o .NET chama ativar de novo se o nome mudou).
    // Clique que pode sair da aba (link, aba, menu): guarda onde a página estava antes de o Blazor trocar.
    function aoApertar() {
        const el = elementoDaAba(ativa);
        if (!el || el.hidden) return;
        const r = rolagens.get(ativa) || { y: 0, elementos: new Map() };
        r.y = window.scrollY;
        rolagens.set(ativa, r);
    }

    function aoMudarTitulo() {
        // Mesmo texto de antes também conta: pode ser outra página (a aba dona do título mudou).
        const t = document.title;
        if (t === tituloNosso) return;
        tituloDaPagina = t;
        if (dotnet) dotnet.invokeMethodAsync('TituloDaPagina', t).catch(() => { });
        if (tituloNosso) porTitulo(tituloNosso);
    }

    function medir() {
        if (!faixa || !dotnet) return;
        const lista = faixa.querySelector('.abas-lista');
        const abas = Array.from(lista.querySelectorAll('.aba'));
        abas.forEach(a => { a.style.display = ''; });
        let fora = [];
        if (!celular.matches) {
            const larguras = abas.map(a => a.getBoundingClientRect().width);
            const total = larguras.reduce((s, l) => s + l, 0);
            // Com o "…" à mostra a lista fica mais estreita; a conta de "cabe tudo" é sem ele.
            const mais = faixa.querySelector('.abas-mais');
            const larguraMais = faixa.classList.contains('com-mais') && mais ? mais.getBoundingClientRect().width : 0;
            const inteira = lista.clientWidth + larguraMais;
            const disponivel = inteira - (larguraMais || 48);
            if (total > inteira + 1) {
                // A ativa sempre fica; as outras entram na ordem até encher (o "…" já tem lugar reservado).
                const iAtiva = abas.findIndex(a => a.classList.contains('ativa'));
                let usado = iAtiva >= 0 ? larguras[iAtiva] : 0;
                abas.forEach((a, i) => {
                    if (i === iAtiva) return;
                    if (usado + larguras[i] <= disponivel) usado += larguras[i];
                    else { a.style.display = 'none'; fora.push(Number(a.dataset.abaId)); }
                });
            }
        } else {
            const a = lista.querySelector('.aba.ativa');
            if (a) a.scrollIntoView({ block: 'nearest', inline: 'nearest' });
        }
        const chaveFora = fora.join(',');
        faixa.classList.toggle('com-mais', fora.length > 0);
        if (chaveFora !== foraAntes) {
            foraAntes = chaveFora;
            dotnet.invokeMethodAsync('AbasForaDaFaixa', fora).catch(() => { });
        }
    }

    return {
        iniciar: function (elemento, ref) {
            faixa = elemento;
            dotnet = ref;
            window.addEventListener('scroll', aoRolar, { capture: true, passive: true });
            window.addEventListener('pointerdown', aoApertar, { capture: true, passive: true });
            window.addEventListener('click', aoApertar, { capture: true, passive: true });
            observadorTitulo = new MutationObserver(aoMudarTitulo);
            observadorTitulo.observe(document.head, { subtree: true, childList: true, characterData: true });
            if (window.ResizeObserver) {
                observadorTamanho = new ResizeObserver(() => medir());
                observadorTamanho.observe(faixa.querySelector('.abas-lista'));
            }
            celular.addEventListener('change', medir);
            let guardadas = null;
            try { guardadas = window.localStorage.getItem(chave); } catch { }
            tituloDaPagina = document.title;
            return { guardadas: guardadas, titulo: document.title };
        },

        guardar: function (json) {
            try { window.localStorage.setItem(chave, json); } catch { }
        },

        /** A aba id está na frente com este título; rolar = acabou de voltar, devolve a rolagem dela. */
        ativar: function (id, titulo, rolar) {
            ativa = id;
            if (titulo) { tituloNosso = titulo; porTitulo(titulo); }
            else if (tituloNosso) { tituloNosso = null; porTitulo(tituloDaPagina); }
            if (!rolar) return;
            // Esta chamada chega depois do lote em que o Blazor voltou a rolagem para o topo. "instant": o
            // site rola suave (scroll-behavior), e aqui é voltar para onde estava.
            const r = rolagens.get(id);
            window.scrollTo({ top: r ? r.y : 0, left: 0, behavior: 'instant' });
            if (r) r.elementos.forEach((pos, el) => {
                if (el.isConnected) el.scrollTo({ top: pos[0], left: pos[1], behavior: 'instant' });
                else r.elementos.delete(el);
            });
        },

        ajustar: function () { medir(); },

        parar: function () {
            window.removeEventListener('scroll', aoRolar, { capture: true });
            window.removeEventListener('pointerdown', aoApertar, { capture: true });
            window.removeEventListener('click', aoApertar, { capture: true });
            celular.removeEventListener('change', medir);
            if (observadorTitulo) observadorTitulo.disconnect();
            if (observadorTamanho) observadorTamanho.disconnect();
            dotnet = null;
            faixa = null;
        }
    };
})();

// Arrastar jogador na montagem da escalação: o Firefox só começa a arrastar se o dataTransfer tiver algum dado,
// e o Blazor não preenche. O resto (onde soltou) fica com o Blazor.
document.addEventListener('dragstart', (e) => {
    if (e.target instanceof Element && e.target.closest('[data-arrastavel]') && e.dataTransfer) {
        e.dataTransfer.effectAllowed = 'move';
        try { e.dataTransfer.setData('text/plain', 'jogador'); } catch { /* ignorado */ }
    }
}, true);

// Álbum de figurinhas como livro: a capa que abre (uma vez por sessão), a folha que vira ao trocar de página
// (uma cópia da folha atual gira por cima enquanto o Blazor desenha a próxima embaixo), o arrastar para o lado
// no celular e as setas do teclado. Com "menos movimento" no sistema, nada gira: a página só troca.
window.cbfvAlbum = (function () {
    const CHAVE_CAPA = 'cbfv-album-capa-aberta';
    const reduzido = window.matchMedia('(prefers-reduced-motion: reduce)');
    let ponte = null;
    let toque = null;
    // A navegação do Blazor volta a tela para o topo; a posição de antes de virar é restaurada depois.
    let rolagem = null;

    function capaJaAberta() {
        try { return sessionStorage.getItem(CHAVE_CAPA) === '1'; } catch { return true; }
    }

    function marcarCapaAberta() {
        try { sessionStorage.setItem(CHAVE_CAPA, '1'); } catch { /* sem armazenamento: a capa volta na próxima */ }
    }

    function esquecerCapa() {
        try { sessionStorage.removeItem(CHAVE_CAPA); } catch { }
    }

    // direcao > 0: para a frente (a folha vira para a esquerda, como num livro); < 0: volta.
    function virar(direcao) {
        rolagem = window.scrollY;
        if (reduzido.matches) return;
        const folha = document.querySelector('.livro-folhas .folha');
        if (!folha) return;
        const r = folha.getBoundingClientRect();
        if (r.width === 0 || r.bottom < 0 || r.top > window.innerHeight) return;

        // Só a parte que está na tela gira (folha comprida no celular não vira um bloco gigante).
        const topo = Math.max(r.top, 0);
        const altura = Math.min(r.bottom, window.innerHeight) - topo;

        const palco = document.createElement('div');
        palco.className = 'folha-virando ' + (direcao < 0 ? 'para-tras' : 'para-frente');
        Object.assign(palco.style, {
            left: r.left + 'px', top: topo + 'px', width: r.width + 'px', height: altura + 'px'
        });

        const lamina = document.createElement('div');
        lamina.className = 'lamina';
        const frente = folha.cloneNode(true);
        frente.removeAttribute('id');
        frente.classList.add('lamina-frente');
        frente.style.marginTop = (r.top - topo) + 'px';
        const verso = document.createElement('div');
        verso.className = 'lamina-verso';
        const sombra = document.createElement('div');
        sombra.className = 'lamina-sombra';
        lamina.append(frente, verso, sombra);
        palco.appendChild(lamina);
        document.body.appendChild(palco);

        // A folha de verdade some até o Blazor trocar o conteúdo (ela tem @key: a nova nasce sem esta classe).
        folha.classList.add('folha-saindo');

        const angulo = direcao < 0 ? 180 : -180;
        const duracao = 750;
        const curva = 'cubic-bezier(.45, .05, .3, 1)';
        lamina.animate([
            { transform: 'rotateY(0deg)' },
            { transform: `rotateY(${angulo * 0.55}deg) skewY(${direcao < 0 ? -1 : 1}deg)`, offset: 0.55 },
            { transform: `rotateY(${angulo}deg)` }
        ], { duration: duracao, easing: curva, fill: 'forwards' });
        sombra.animate([{ opacity: 0 }, { opacity: 0.55, offset: 0.5 }, { opacity: 0 }], { duration: duracao, easing: 'ease-in-out', fill: 'forwards' });
        palco.animate([{ opacity: 1 }, { opacity: 1, offset: 0.85 }, { opacity: 0 }], { duration: duracao, fill: 'forwards' })
            .onfinish = () => { palco.remove(); folha.classList.remove('folha-saindo'); };
    }

    function digitando(el) {
        return el && (el.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(el.tagName));
    }

    function aoTeclar(e) {
        if (!ponte || e.altKey || e.ctrlKey || e.metaKey || digitando(document.activeElement)) return;
        if (!document.querySelector('.livro-folhas')) return;
        if (document.querySelector('.abertura-fundo, .compartilhar-fundo, .modal.show')) return;
        if (e.key === 'ArrowRight') { e.preventDefault(); ponte.invokeMethodAsync('Virar', true); }
        else if (e.key === 'ArrowLeft') { e.preventDefault(); ponte.invokeMethodAsync('Virar', false); }
    }

    function aoTocar(e) {
        if (!e.target.closest || !e.target.closest('.livro-folhas') || e.touches.length !== 1) { toque = null; return; }
        toque = { x: e.touches[0].clientX, y: e.touches[0].clientY, t: Date.now() };
    }

    function aoSoltar(e) {
        if (!ponte || !toque) return;
        const dx = e.changedTouches[0].clientX - toque.x;
        const dy = e.changedTouches[0].clientY - toque.y;
        const rapido = Date.now() - toque.t < 600;
        toque = null;
        // Arrasto de verdade para o lado (não rolagem): longe o bastante, mais de lado que para cima e rápido.
        if (rapido && Math.abs(dx) > 70 && Math.abs(dx) > Math.abs(dy) * 1.8)
            ponte.invokeMethodAsync('Virar', dx < 0);
    }

    function ligar(dotnet) {
        desligar();
        ponte = dotnet;
        document.addEventListener('keydown', aoTeclar);
        document.addEventListener('touchstart', aoTocar, { passive: true });
        document.addEventListener('touchend', aoSoltar, { passive: true });
    }

    function desligar() {
        ponte = null;
        document.removeEventListener('keydown', aoTeclar);
        document.removeEventListener('touchstart', aoTocar);
        document.removeEventListener('touchend', aoSoltar);
    }

    function topoDoLivro() {
        if (rolagem !== null) {
            window.scrollTo({ top: rolagem, behavior: 'instant' });
            rolagem = null;
        }
        const livro = document.querySelector('.livro-folhas');
        if (!livro) return;
        const r = livro.getBoundingClientRect();
        if (r.top < 0) window.scrollBy({ top: r.top - 70, behavior: reduzido.matches ? 'auto' : 'smooth' });
    }

    return {
        capaJaAberta, marcarCapaAberta, esquecerCapa, virar, ligar, desligar, topoDoLivro,
        movimentoReduzido: () => reduzido.matches
    };
})();

// Relógio dos leilões do mercado (MarketItemCard.razor): o servidor escreve quanto falta em data-contagem-ms
// e o navegador conta os segundos. O cartão só volta do servidor quando muda (lance) ou o leilão encerra.
// Mexe só no texto (nodeValue) do nó que o Blazor criou, para o próximo desenho dele continuar valendo.
(function () {
    const fimPorElemento = new WeakMap();
    const dois = n => String(n).padStart(2, '0');

    function marcar(el, agora) {
        const base = el.getAttribute('data-contagem-ms');
        const atual = fimPorElemento.get(el);
        if (!atual || atual.base !== base) fimPorElemento.set(el, { base: base, fim: agora + Number(base) });
    }

    function escrever(el, agora) {
        const s = Math.max(0, Math.floor((fimPorElemento.get(el).fim - agora) / 1000));
        const texto = dois(Math.floor(s / 3600)) + ':' + dois(Math.floor(s % 3600 / 60)) + ':' + dois(s % 60);
        const no = el.firstChild;
        if (no && no.nodeType === Node.TEXT_NODE) {
            if (no.nodeValue !== texto) no.nodeValue = texto;
        }
    }

    function tique() {
        const agora = Date.now();
        document.querySelectorAll('[data-contagem-ms]').forEach(el => { marcar(el, agora); escrever(el, agora); });
    }

    // Cartão novo ou redesenhado: guarda a hora certa do fim na hora em que chega, não no próximo segundo.
    function observar() {
        new MutationObserver(() => {
            const agora = Date.now();
            document.querySelectorAll('[data-contagem-ms]').forEach(el => marcar(el, agora));
        }).observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ['data-contagem-ms'] });
        tique();
        setInterval(tique, 1000);
    }

    if (document.body) observar(); else document.addEventListener('DOMContentLoaded', observar);
})();
