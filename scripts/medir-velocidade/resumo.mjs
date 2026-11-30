// Mediana por página e modo (fria/quente) do JSON do medir.mjs.
// Uso: node scripts/medir-velocidade/resumo.mjs saida.json
import fs from 'node:fs';
const dados = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
const med = a => { const v = a.filter(x => typeof x === 'number' && x > 0).sort((x, y) => x - y); return v.length ? v[Math.floor((v.length - 1) / 2)] : null; };
const s = v => v == null ? '—' : v >= 1000 ? (v / 1000).toFixed(1) + ' s' : Math.round(v) + ' ms';
const kb = v => v == null ? '—' : Math.round(v) + ' KB';
const grupos = {};
for (const r of dados) (grupos[r.pagina + '|' + r.modo] ??= []).push(r);
console.log('pagina | modo | n | TTFB | FCP | Conectado | Pronta | LCP | CLS(max) | baixou (rede) | Blazor até pronta (aberto) | WS na rede (só site local) | WS comprimido | LCP el | falhas');
for (const [k, rs] of Object.entries(grupos)) {
  const [p, m] = k.split('|');
  const cls = Math.max(...rs.map(r => r.cls || 0));
  const semPronta = rs.filter(r => r.pronta == null).length;
  console.log([p.replace(/[0-9a-f-]{36}/, '{id}'), m, rs.length, s(med(rs.map(r => r.ttfb))), s(med(rs.map(r => r.fcp))), s(med(rs.map(r => r.conectado))),
    s(med(rs.map(r => r.pronta))), s(med(rs.map(r => r.lcp))), cls.toFixed(3), kb(med(rs.map(r => r.kbRede ?? r.kb))), kb(med(rs.map(r => r.blazorKb))), kb(med(rs.map(r => r.kbWsRede))),
    rs.every(r => r.comprimido) ? 'sim' : rs.some(r => r.comprimido) ? 'às vezes' : 'não',
    [...new Set(rs.map(r => r.lcpEl))].join(' / '), (semPronta ? `${semPronta} sem pronta ` : '') + [...new Set(rs.flatMap(r => r.falhas || []))].join(',')].join(' | '));
}
