// Mağaza şartı: uygulama kurulu olmadan hesap silme. Kod doğrulanır, dönen kısa süreli oturumla hesap silinir.
const $ = id => document.getElementById(id), say = t => { $('msg').textContent = t; };
const post = (path, body) => fetch(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
const run = (form, work) => form.addEventListener('submit', async e => {
  e.preventDefault(); const b = form.querySelector('button'); b.disabled = true; say('...');
  try { await work(); } catch { say('Bağlantı kurulamadı, yeniden dene. / Connection failed, try again.'); } finally { b.disabled = false; }
});
const fail = async r => say(r.status === 429 ? 'Çok sık denendi, biraz sonra dene. / Too many attempts, try later.' : ((await r.json().catch(() => ({}))).error || 'Hata / Error ' + r.status));
run($('f1'), async () => {
  const r = await post('/v1/auth/email/start', { email: $('email').value, lang: (navigator.language || 'en').slice(0, 2) });
  if (!r.ok) return fail(r);
  $('f2').hidden = false; $('code').focus(); say('Kod gönderildi, e-postana bak. / Code sent, check your email.');
});
run($('f2'), async () => {
  const r = await post('/v1/auth/email/verify', { email: $('email').value, code: $('code').value, onlyExisting: true });
  if (!r.ok) return fail(r);
  const d = await fetch('/v1/account', { method: 'DELETE', headers: { Authorization: 'Bearer ' + (await r.json()).token } });
  if (!d.ok) return fail(d);
  $('f1').hidden = $('f2').hidden = true; say('Hesabın ve tüm verilerin silindi. / Your account and all data were deleted.');
});
