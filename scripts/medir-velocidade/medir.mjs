// Medição de laboratório da velocidade do site, como um celular comum em rede ruim:
// Chrome headless (CPU 4x mais lenta, tela de celular, toque) atrás de um proxy "Slow 4G" do Lighthouse
// (150 ms de ida e volta por pacote, 1,6 Mbps de descida, 750 Kbps de subida). O proxy atrasa também o
// WebSocket do Blazor, que o throttling do DevTools não pega. Sem dependências (Node 22+ e o Chrome instalado).
//
// Uso (no Git Bash, MSYS_NO_PATHCONV=1 para "/home" não virar caminho do Windows):
//   MSYS_NO_PATHCONV=1 node scripts/medir-velocidade/medir.mjs <site> <cargasFrias> <cargasQuentes> <saida.json> /home /liga ...
//   node scripts/medir-velocidade/resumo.mjs <saida.json>
// Fria = navegador sem cache; quente = a mesma página de novo, com cache. LAB_RTT=340 soma os ~190 ms
// até o Render (EUA) quando o site medido é a cópia local.
//
// "Pronta" = do clique no link até a página sair do esqueleto (e do spinner) com o Blazor conectado (a mesma conta do
// wwwroot/js/medicao.js, que mede os usuários reais em /admin/desempenho).
import net from 'node:net';
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';

const [base, friasS, quentesS, saida, ...caminhos] = process.argv.slice(2);
const FRIAS = +friasS, QUENTES = +quentesS;
const RTT = +(process.env.LAB_RTT || 150), DESCE = 1.6 * 1024 * 1024 / 8, SOBE = 750 * 1024 / 8; // Slow 4G do Lighthouse, no nível do pacote (bytes/s)
const CHROME = 'C:/Program Files/Google/Chrome/Application/chrome.exe';

// ---------- proxy com atraso e banda dividida ----------
const livre = { desce: 0, sobe: 0 };
const PERMITIDOS = [new URL(base).hostname, 'fonts.googleapis.com', 'fonts.gstatic.com'];
const bloqueados = new Set();
let desceWs = 0, desceTotal = 0; // bytes que desceram pela rede (o que o celular baixa de verdade, já comprimido)
// Fila por conexão: os pedaços saem sempre na ordem em que chegaram (timers soltos podiam inverter e quebrar o TLS).
function moldar(origem, destino, sentido, ehWs) {
  const taxa = sentido === 'desce' ? DESCE : SOBE;
  const fila = []; let timer = null, fim = false;
  function drenar() {
    timer = null;
    const agora = Date.now();
    while (fila.length && fila[0].quando <= agora) { const { pedaco } = fila.shift(); if (!destino.destroyed) destino.write(pedaco); }
    if (fila.length) timer = setTimeout(drenar, Math.max(1, fila[0].quando - agora));
    else if (fim && !destino.destroyed) destino.end();
  }
  origem.on('data', (pedaco) => {
    if (sentido === 'desce') { desceTotal += pedaco.length; if (ehWs) desceWs += pedaco.length; }
    const agora = Date.now();
    const inicio = Math.max(agora, livre[sentido]);
    livre[sentido] = inicio + (pedaco.length / taxa) * 1000;
    fila.push({ pedaco, quando: livre[sentido] + RTT / 2 });
    if (!timer) timer = setTimeout(drenar, Math.max(1, fila[0].quando - agora));
  });
  origem.on('end', () => { fim = true; if (!timer) drenar(); });
  origem.on('error', () => destino.destroy());
}
const proxy = net.createServer((cliente) => {
  cliente.on("error", () => {});
  cliente.once('data', (primeiro) => {
    const linha = primeiro.toString('latin1').split('\r\n')[0];
    const [metodo, alvo] = linha.split(' ');
    let host, porta, inicial = null;
    if (metodo === 'CONNECT') { [host, porta] = alvo.split(':'); }
    else { const u = new URL(alvo); host = u.hostname; porta = u.port || 80; inicial = primeiro; }
    // Só o site e as fontes passam; o resto (atualização do Chrome etc.) não divide a banda do teste.
    if (!PERMITIDOS.some(h => host === h || host.endsWith('.' + h))) {
      bloqueados.add(host); cliente.end('HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\n\r\n'); return;
    }
    const servidor = net.connect(+porta, host, () => {
      if (metodo === 'CONNECT') cliente.write('HTTP/1.1 200 Connection Established\r\n\r\n');
      else servidor.write(inicial);
      moldar(cliente, servidor, 'sobe');
      // Site local (http): o Chrome só abre túnel (CONNECT) para o WebSocket, então é ele que passa aqui.
      moldar(servidor, cliente, 'desce', metodo === 'CONNECT' && (host === 'localhost' || host === '127.0.0.1'));
    });
    servidor.on('error', () => cliente.destroy());
    cliente.on('error', () => servidor.destroy());
  });
});
await new Promise(r => proxy.listen(0, '127.0.0.1', r));
const portaProxy = proxy.address().port;

// ---------- Chrome ----------
const perfil = path.join(os.tmpdir(), 'cbfv-medir-' + Date.now());
const chrome = spawn(CHROME, ['--headless=new', '--remote-debugging-port=0', `--user-data-dir=${perfil}`,
  '--no-first-run', '--no-default-browser-check', '--disable-background-networking', '--disable-component-update',
  '--disable-sync', '--no-pings', '--disable-domain-reliability', '--disable-features=OptimizationHints,MediaRouter,Translate', `--proxy-server=http://127.0.0.1:${portaProxy}`,
  '--proxy-bypass-list=<-loopback>', '--ignore-certificate-errors', 'about:blank'], { stdio: ['ignore', 'ignore', 'pipe'] });
const wsUrl = await new Promise((ok) => {
  let buf = '';
  chrome.stderr.on('data', d => { buf += d; const m = buf.match(/DevTools listening on (ws:\S+)/); if (m) ok(m[1]); });
});
const ws = new WebSocket(wsUrl);
await new Promise(r => ws.addEventListener('open', r));
let seq = 0; const pend = new Map(); const ouvintes = [];
ws.addEventListener('message', (ev) => {
  const msg = JSON.parse(ev.data);
  if (msg.id && pend.has(msg.id)) { const { ok, erro } = pend.get(msg.id); pend.delete(msg.id); msg.error ? erro(new Error(JSON.stringify(msg.error))) : ok(msg.result); }
  else ouvintes.forEach(f => f(msg));
});
const cdp = (method, params = {}, sessionId) => new Promise((ok, erro) => {
  const id = ++seq; pend.set(id, { ok, erro }); ws.send(JSON.stringify({ id, method, params, sessionId }));
});

// Coletor que roda antes de tudo na página (não depende do medicao.js, para medir a produção também).
const COLETOR = `(() => {
  const r = window.__lab = { lcp: 0, fcp: 0, cls: 0, pulos: [], lcpEl: '' };
  const nome = n => !n ? '?' : n.nodeType !== 1 ? (n.parentElement ? nome(n.parentElement) + '>#text' : '#text') : n.tagName.toLowerCase() + (n.id ? '#' + n.id : '') + (n.className && typeof n.className === 'string' ? '.' + n.className.trim().split(/\\s+/).slice(0, 3).join('.') : '');
  new PerformanceObserver(l => l.getEntries().forEach(e => { r.lcp = e.renderTime || e.loadTime || e.startTime; r.lcpEl = nome(e.element) + (e.url ? ' ' + e.url.split('/').pop() : ''); })).observe({ type: 'largest-contentful-paint', buffered: true });
  new PerformanceObserver(l => l.getEntries().forEach(e => { if (!e.hadRecentInput && e.value > 0.01) r.pulos.push({ t: Math.round(e.startTime), v: +e.value.toFixed(3), de: (e.sources || []).map(s => nome(s.node)).slice(0, 3) }); })).observe({ type: 'layout-shift', buffered: true });
  new PerformanceObserver(l => l.getEntries().forEach(e => { if (e.name === 'first-contentful-paint') r.fcp = e.startTime; })).observe({ type: 'paint', buffered: true });
  let jan = 0, ini = 0, ult = 0;
  new PerformanceObserver(l => l.getEntries().forEach(e => { if (e.hadRecentInput) return;
    if (jan > 0 && (e.startTime - ult > 1000 || e.startTime - ini > 5000)) jan = 0; if (jan === 0) ini = e.startTime;
    jan += e.value; ult = e.startTime; if (jan > r.cls) r.cls = jan; })).observe({ type: 'layout-shift', buffered: true });
})();`;

async function medir(sessionId, url) {
  let blazorKb = 0, extensoes = ''; const desceAntes = desceTotal, wsAntes = desceWs;
  let bytes = 0, pedidos = 0, docTs = 0, conectadoTs = 0, msgs = 0, transporte = '', falhas = [];
  const blazor = new Set();
  const ouvir = (m) => {
    if (m.sessionId !== sessionId) return;
    const p = m.params;
    switch (m.method) {
      case 'Network.requestWillBeSent':
        if (!docTs && p.type === 'Document') docTs = p.timestamp;
        if (p.request.url.includes('/_blazor?id=')) { blazor.add(p.requestId); if (!transporte) transporte = p.request.method === 'GET' ? 'sse/lp' : transporte; }
        break;
      case 'Network.webSocketCreated':
        if (p.url.includes('_blazor')) { blazor.add(p.requestId); transporte = 'ws'; }
        break;
      case 'Network.webSocketHandshakeResponseReceived':
        if (blazor.has(p.requestId) && !conectadoTs) conectadoTs = p.timestamp;
        if (blazor.has(p.requestId)) { const h = p.response.headers || {}; extensoes = h['Sec-WebSocket-Extensions'] || h['sec-websocket-extensions'] || ''; }
        break;
      case 'Network.webSocketFrameReceived':
        if (blazor.has(p.requestId)) { msgs++; if (pronta == null) blazorKb += (p.response.opcode === 2 ? p.response.payloadData.length * 3 / 4 : p.response.payloadData.length) / 1024; }
        break;
      case 'Network.responseReceived':
        if (blazor.has(p.requestId) && !conectadoTs) conectadoTs = p.timestamp;
        break;
      case 'Network.dataReceived':
        if (blazor.has(p.requestId)) msgs++;
        break;
      case 'Network.webSocketClosed':
        if (blazor.has(p.requestId)) falhas.push('ws fechou');
        break;
      case 'Network.loadingFailed':
        if (blazor.has(p.requestId) || p.type === 'WebSocket') falhas.push((p.type || '') + ' ' + p.errorText);
        break;
      case 'Network.loadingFinished':
        bytes += p.encodedDataLength; pedidos++;
        if (blazor.has(p.requestId)) msgs++;
        break;
    }
  };
  let pronta = null;
  ouvintes.push(ouvir);
  await cdp('Page.navigate', { url }, sessionId);
  const t0 = Date.now();
  while (Date.now() - t0 < 45000) {
    await new Promise(ok => setTimeout(ok, 100));
    if (msgs < 2) continue;
    const v = await cdp('Runtime.evaluate', { expression: "document.body && !document.querySelector('.esqueleto') && ![...document.querySelectorAll('.spinner-border')].some(e => e.offsetParent) ? performance.now() : 0", returnByValue: true }, sessionId).catch(() => null);
    if (v && v.result && v.result.value) { pronta = v.result.value; break; }
  }
  await new Promise(ok => setTimeout(ok, 1500)); // CLS/LCP que chegam logo depois
  const fim = await cdp('Runtime.evaluate', { expression: `JSON.stringify({ ...window.__lab, ttfb: performance.getEntriesByType('navigation')[0].responseStart })`, returnByValue: true }, sessionId);
  ouvintes.splice(ouvintes.indexOf(ouvir), 1);
  const x = JSON.parse(fim.result.value);
  return { ttfb: x.ttfb, fcp: x.fcp, lcp: x.lcp, cls: x.cls, conectado: conectadoTs && docTs ? (conectadoTs - docTs) * 1000 : null,
    transporte, falhas, pronta, blazorKb, comprimido: extensoes.includes('deflate'), kbRede: (desceTotal - desceAntes) / 1024, kbWsRede: (desceWs - wsAntes) / 1024, kb: bytes / 1024, pedidos, lcpEl: x.lcpEl, pulos: x.pulos };
}

async function novaAba() {
  const { browserContextId } = await cdp('Target.createBrowserContext');
  const { targetId } = await cdp('Target.createTarget', { url: 'about:blank', browserContextId });
  const { sessionId } = await cdp('Target.attachToTarget', { targetId, flatten: true });
  for (const [m, p] of [['Network.enable', {}], ['Page.enable', {}], ['Runtime.enable', {}],
    ['Emulation.setCPUThrottlingRate', { rate: 4 }],
    ['Emulation.setDeviceMetricsOverride', { width: 412, height: 823, deviceScaleFactor: 2.625, mobile: true, screenWidth: 412, screenHeight: 823 }],
    ['Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }],
    ['Network.setUserAgentOverride', { userAgent: 'Mozilla/5.0 (Linux; Android 11; moto g power (2022)) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36' }],
    ['Page.addScriptToEvaluateOnNewDocument', { source: COLETOR }]]) await cdp(m, p, sessionId);
  return { sessionId, browserContextId };
}

// Aquecimento: a primeira carga de um Chrome novo sai torta; não entra na conta.
{ const aba = await novaAba(); await medir(aba.sessionId, base + caminhos[0]).catch(() => null);
  await cdp('Target.disposeBrowserContext', { browserContextId: aba.browserContextId }); }
const resultados = [];
for (const c of caminhos) {
  for (let i = 0; i < FRIAS; i++) {
    const aba = await novaAba();
    const fria = await medir(aba.sessionId, base + c);
    resultados.push({ pagina: c, modo: 'fria', ...fria });
    console.error(c, 'fria', JSON.stringify(fria));
    if (i < QUENTES) {
      await cdp('Page.navigate', { url: 'about:blank' }, aba.sessionId);
      const quente = await medir(aba.sessionId, base + c);
      resultados.push({ pagina: c, modo: 'quente', ...quente });
      console.error(c, 'quente', JSON.stringify(quente));
    }
    await cdp('Target.disposeBrowserContext', { browserContextId: aba.browserContextId });
  }
}
fs.writeFileSync(saida, JSON.stringify(resultados, null, 1));
console.error('bloqueados:', [...bloqueados].join(' '));
ws.close(); chrome.kill(); proxy.close();
setTimeout(() => { try { fs.rmSync(perfil, { recursive: true, force: true }); } catch { } process.exit(0); }, 500);
