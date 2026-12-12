/*
 * YelG Advisory public site: the prototype's component logic (B-Ar.dc.html / B-En.dc.html) as small vanilla
 * modules over server-rendered markup. Texts come from the page (data-* attributes and the JSON blocks the
 * views write); nothing here holds copy.
 */
(function () {
  'use strict';

  var doc = document;

  function $(sel, root) { return (root || doc).querySelector(sel); }
  function $$(sel, root) { return Array.prototype.slice.call((root || doc).querySelectorAll(sel)); }
  function json(id) { var el = doc.getElementById(id); return el ? JSON.parse(el.textContent) : null; }
  function reduced() { try { return window.matchMedia('(prefers-reduced-motion: reduce)').matches; } catch (e) { return false; } }

  /* A real email address and phone number, as the server's ContactRules: placeholder and throwaway addresses,
     mistyped mail domains and made-up numbers are refused. A number may be from any country: with a + (or 00) it
     has to start with a real country code; written the Egyptian way (01…) it must be a real mobile. */
  var CODES2 = ' 20 27 30 31 32 33 34 36 39 40 41 43 44 45 46 47 48 49 51 52 53 54 55 56 57 58 60 61 62 63 64 65 66 81 82 84 86 90 91 92 93 94 95 98 ';
  var CODES3 = [[211, 213], [216, 216], [218, 218], [220, 258], [260, 269], [290, 291], [297, 299], [350, 359], [370, 378], [380, 383], [385, 387],
    [389, 389], [420, 421], [423, 423], [500, 509], [590, 599], [670, 670], [672, 683], [685, 692], [850, 850], [852, 853], [855, 856],
    [880, 880], [886, 886], [960, 968], [970, 977], [992, 996], [998, 998]];
  function countryCodeLength(digits) {
    if (digits.charAt(0) === '1' || digits.charAt(0) === '7') return 1;
    if (CODES2.indexOf(' ' + digits.slice(0, 2) + ' ') >= 0) return 2;
    var three = Number(digits.slice(0, 3));
    for (var i = 0; i < CODES3.length; i++) if (three >= CODES3[i][0] && three <= CODES3[i][1]) return 3;
    return 0;
  }
  var PLACEHOLDER_NAMES = ' test testing tester asd asdf asdasd qwe qwerty abc abcd xyz xxx fake noemail nomail none null na example sample demo email mail name user anonymous 123 1234 12345 123456 ';
  var REFUSED_DOMAINS = ' example.com example.org example.net test.com test.test email.com mail.com domain.com' +
    ' mailinator.com yopmail.com guerrillamail.com guerrillamail.net sharklasers.com 10minutemail.com tempmail.com temp-mail.org tempmail.net' +
    ' trashmail.com getnada.com dispostable.com maildrop.cc fakeinbox.com throwawaymail.com mailnesia.com moakt.com emailondeck.com' +
    ' gmial.com gmai.com gamil.com gnail.com gmail.co gmail.con gmail.cm gmal.com gmaill.com hotmial.com hotmai.com hotmail.con hotmail.co' +
    ' yaho.com yahooo.com yahoo.con yahoo.co outlok.com outlook.con outlook.co icloud.con live.con ';
  function validEmail(value) {
    var email = (value || '').trim();
    if (!email || email.length > 256 || !/^[A-Za-z0-9._%+\-]+@(?:[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?\.)+[A-Za-z]{2,}$/.test(email)) return false;
    var at = email.lastIndexOf('@'), local = email.slice(0, at).toLowerCase(), domain = email.slice(at + 1).toLowerCase();
    if (local.charAt(0) === '.' || local.charAt(local.length - 1) === '.' || local.indexOf('..') >= 0) return false;
    if (local.length > 2 && local.split(local.charAt(0)).join('') === '') return false;
    return PLACEHOLDER_NAMES.indexOf(' ' + local + ' ') < 0 && REFUSED_DOMAINS.indexOf(' ' + domain + ' ') < 0;
  }
  function validPhone(value) {
    var phone = (value || '').trim();
    if (phone.length > 40 || !/^[+0-9][0-9\s()\-]{6,}$/.test(phone)) return false;
    var international = phone.charAt(0) === '+', digits = phone.replace(/[^0-9]/g, '');
    if (!international && digits.slice(0, 2) === '00') { international = true; digits = digits.slice(2); }
    if (digits.length < 8 || digits.length > 15) return false;
    if (/(\d)\1{6}/.test(digits)) return false;
    for (var i = 0; i + 9 <= digits.length; i++) {
      var w = digits.substr(i, 9);
      if ('01234567890123456789'.indexOf(w) >= 0 || '98765432109876543210'.indexOf(w) >= 0) return false;
    }
    function mobile(n) { return n.length === 10 && '0125'.indexOf(n.charAt(1)) >= 0; }
    if (international) {
      var code = countryCodeLength(digits);
      if (!code) return false;
      if (digits.charAt(0) === '1') return digits.length === 11;
      if (digits.length - code < 6) return false;
    }
    if (international && digits.slice(0, 2) === '20') {
      var national = digits.slice(2);
      if (national.charAt(0) === '0') national = national.slice(1);
      return national.charAt(0) === '1' ? mobile(national) : national.length >= 8 && national.length <= 10;
    }
    if (international) return true;
    /* without a country code the number has to be Egyptian, written the local way (010…, 02…, 03…) */
    if (digits.charAt(0) !== '0') return false;
    if (digits.slice(0, 2) === '01') return mobile(digits.slice(1));
    return digits.length === 9 || digits.length === 10;
  }

  /* Scrolls to a section and moves focus there (after the DOM update), as the prototype's goTo(). */
  function goTo(id, focusId) {
    setTimeout(function () {
      var el = doc.getElementById(id);
      if (!el) return;
      el.scrollIntoView({ behavior: reduced() ? 'auto' : 'smooth', block: 'start' });
      var f = doc.getElementById(focusId || id);
      if (f && f.focus) f.focus({ preventScroll: true });
    }, 30);
  }

  /* Arrow keys, Home and End move between the tabs of a tablist (focus follows selection). */
  function tabKeys(list, select) {
    list.addEventListener('keydown', function (e) {
      var tabs = $$('[role="tab"]', list).filter(function (t) { return !t.hidden; });
      var i = tabs.indexOf(doc.activeElement);
      if (i < 0) return;
      var rtl = getComputedStyle(list).direction === 'rtl';
      var next = { ArrowRight: rtl ? i - 1 : i + 1, ArrowLeft: rtl ? i + 1 : i - 1, Home: 0, End: tabs.length - 1 }[e.key];
      if (next === undefined) return;
      e.preventDefault();
      var tab = tabs[(next + tabs.length) % tabs.length];
      tab.focus();
      select(tab);
    });
  }

  function setTabs(tabs, active, onClass) {
    tabs.forEach(function (t) {
      var on = t === active;
      t.setAttribute('aria-selected', on ? 'true' : 'false');
      t.tabIndex = on ? 0 : -1;
      t.classList.toggle(onClass, on);
    });
  }

  /* ---------- mobile menu ---------- */
  function menu() {
    var btn = $('.menuBtn'), nav = doc.getElementById('mobileNav');
    if (!btn || !nav) return;
    function set(open) { nav.hidden = !open; btn.setAttribute('aria-expanded', open ? 'true' : 'false'); }
    btn.addEventListener('click', function () { set(nav.hidden); });
    $$('a', nav).forEach(function (a) { a.addEventListener('click', function () { set(false); }); });
    doc.addEventListener('keydown', function (e) { if (e.key === 'Escape' && !nav.hidden) { set(false); btn.focus(); } });
  }

  /* ---------- language switch: stay on the same part of the page ---------- */
  function languageSwitch() {
    $$('[data-lang-switch]').forEach(function (a) {
      a.addEventListener('click', function (e) {
        if (!location.hash) return;
        e.preventDefault();
        location.href = a.getAttribute('href') + location.hash;
      });
    });
  }

  /* ---------- consultation form: pre-fill (used by services, ways to work, self-check) ---------- */
  var form = {
    el: null,
    prefill: function (service, message, score) {
      if (!this.el) return;
      var select = this.el.elements.service, text = this.el.elements.message;
      if (service && $$('option', select).some(function (o) { return o.value === service; })) select.value = service;
      if (message && !text.value) text.value = message;
      // the self-check result travels with the enquiry
      if (score !== undefined) this.el.elements.selfCheckScore.value = score;
      this.clear('service');
    },
    clear: function (name) {
      if (!this.el) return;
      var field = this.el.elements[name], err = this.error(name);
      if (field) field.setAttribute('aria-invalid', 'false');
      if (err) { err.hidden = true; err.textContent = ''; }
    },
    error: function (name) { return doc.getElementById({ name: 'eName', email: 'eEmail', company: 'eCompany', phone: 'ePhone', service: 'eService', message: 'eMsg' }[name]); }
  };

  function consultForm() {
    var el = doc.getElementById('consultForm');
    if (!el) return;
    form.el = el;
    var messages = JSON.parse(el.getAttribute('data-messages') || '{}');
    var summaryTemplate = el.getAttribute('data-error-summary') || '';
    var summary = $('[data-error-summary-box]', el);
    var order = ['name', 'email', 'company', 'phone', 'service', 'message'];

    function values() {
      var f = el.elements;
      return { name: f.name.value, email: f.email.value, company: f.company.value, phone: f.phone.value, service: f.service.value, message: f.message.value };
    }

    // the prototype's validate(), with the same rules and messages
    function validate(f) {
      var e = {};
      if (!f.name || f.name.trim().length < 2) e.name = messages.name;
      if (!validEmail(f.email)) e.email = messages.email;
      if (!f.company || f.company.trim().length < 2) e.company = messages.company;
      if (!validPhone(f.phone)) e.phone = messages.phone;
      if (!f.service) e.service = messages.service;
      if (!f.message || f.message.trim().length < 20) e.message = messages.message;
      return e;
    }

    order.forEach(function (name) {
      var field = el.elements[name];
      if (!field) return;
      field.addEventListener(field.type === 'checkbox' || field.tagName === 'SELECT' ? 'change' : 'input', function () {
        form.clear(name);
        var left = order.filter(function (n) { var x = form.error(n); return x && !x.hidden; }).length;
        if (!left) summary.hidden = true;
        else $('strong', summary).textContent = summaryTemplate.replace('{count}', left);
      });
    });

    var sent = $('[data-sent]', el), failed = $('[data-failed]', el), button = $('.cform-submit', el), busy = false;

    function show(errs) {
      var count = 0, first = null;
      order.forEach(function (name) {
        var field = el.elements[name], err = form.error(name);
        if (errs[name]) {
          count++;
          if (!first) first = field;
          field.setAttribute('aria-invalid', 'true');
          err.textContent = errs[name];
          err.hidden = false;
        } else {
          form.clear(name);
        }
      });
      if (count) {
        $('strong', summary).textContent = summaryTemplate.replace('{count}', count);
        summary.hidden = false;
        setTimeout(function () { first.focus(); }, 30);
      } else {
        summary.hidden = true;
      }
      return count;
    }

    function done(box) {
      box.hidden = false;
      setTimeout(function () { box.focus(); }, 30);
    }

    el.addEventListener('submit', function (ev) {
      ev.preventDefault();
      if (busy) return;
      sent.hidden = true;
      failed.hidden = true;
      if (show(validate(values()))) return;

      // the server checks everything again; the success message shows only once the enquiry is saved
      busy = true;
      button.disabled = true;
      el.setAttribute('aria-busy', 'true');
      fetch(el.action, { method: 'POST', body: new FormData(el), credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
        .then(function (r) { return r.json().catch(function () { return {}; }).then(function (d) { return { status: r.status, data: d }; }); })
        .then(function (res) {
          if (res.status === 200 && res.data.ok) {
            el.reset();
            el.elements.selfCheckScore.value = '';
            done(sent);
          } else if (res.status === 422 && res.data.errors) {
            show(res.data.errors);
          } else {
            done(failed);
          }
        })
        .catch(function () { done(failed); })
        .then(function () {
          busy = false;
          button.disabled = false;
          el.removeAttribute('aria-busy');
        });
    });

    $$('[data-prefill]').forEach(function (a) {
      a.addEventListener('click', function () { form.prefill(a.getAttribute('data-prefill')); });
    });
  }

  /* ---------- services: category tabs and the detail panel ---------- */
  function services() {
    var section = doc.getElementById('services');
    if (!section) return;
    var data = json('svcData') || [];
    var byKey = {};
    data.forEach(function (s) { byKey[s.key] = s; });
    var list = $('[role="tablist"]', section), tabs = $$('[role="tab"]', list);
    var panel = doc.getElementById('svcPanel'), cards = $$('article.svc', section);
    var detail = doc.getElementById('svcDetail');
    var current = 'all', open = null;

    function pick(tab) {
      current = tab.getAttribute('data-cat');
      setTabs(tabs, tab, 'ctab-on');
      panel.setAttribute('aria-labelledby', tab.id);
      cards.forEach(function (c) { c.hidden = current !== 'all' && c.getAttribute('data-cat') !== current; });
    }

    function show(key) {
      var s = byKey[key];
      if (!s) return;
      open = key;
      cards.forEach(function (c) {
        var on = c.getAttribute('data-service') === key;
        c.classList.toggle('svc-on', on);
        $('.tlink', c).setAttribute('aria-expanded', on ? 'true' : 'false');
      });
      $('[data-detail="icon"]', detail).className = 'ico ic-' + s.icon;
      $('[data-detail="cat"]', detail).textContent = s.catLabel;
      $('[data-detail="name"]', detail).textContent = s.name;
      $('[data-detail="long"]', detail).textContent = s.long;
      var ul = $('[data-detail="items"]', detail);
      ul.textContent = '';
      s.items.forEach(function (t) { var li = doc.createElement('li'); li.textContent = t; ul.appendChild(li); });
      detail.hidden = false;
      goTo('svcDetail');
    }

    function close() {
      open = null;
      detail.hidden = true;
      cards.forEach(function (c) { c.classList.remove('svc-on'); $('.tlink', c).setAttribute('aria-expanded', 'false'); });
      goTo('services', 'cat-' + current);
    }

    tabs.forEach(function (t) { t.addEventListener('click', function () { pick(t); }); });
    tabKeys(list, pick);
    $$('[data-open-service]', section).forEach(function (a) {
      a.addEventListener('click', function (e) { e.preventDefault(); show(a.getAttribute('data-open-service')); });
    });
    $('[data-close-service]', detail).addEventListener('click', close);
    $('[data-detail="discuss"]', detail).addEventListener('click', function () { if (open) form.prefill(open); });
    // footer links open a category
    $$('[data-footer-cat]').forEach(function (a) {
      a.addEventListener('click', function () {
        var tab = doc.getElementById('cat-' + a.getAttribute('data-footer-cat'));
        if (tab) pick(tab);
      });
    });
  }

  /* ---------- mission / vision / goals tabs ---------- */
  function purpose() {
    var list = $('.purpose [role="tablist"]');
    if (!list) return;
    var tabs = $$('[role="tab"]', list), panel = doc.getElementById('pp');
    function pick(tab) {
      setTabs(tabs, tab, 'tabbtn-on');
      panel.setAttribute('aria-labelledby', tab.id);
      var i = tab.getAttribute('data-tab');
      $$('[data-tab-panel]', panel).forEach(function (p) { p.hidden = p.getAttribute('data-tab-panel') !== i; });
    }
    tabs.forEach(function (t) { t.addEventListener('click', function () { pick(t); }); });
    tabKeys(list, pick);
  }

  /* ---------- financial self-check ---------- */
  function selfCheck() {
    var root = $('[data-quiz]');
    var data = json('quizData');
    if (!root || !data) return;
    var q = function (name) { return $('[data-quiz="' + name + '"]', root); };
    var run = $('[data-quiz-run]', root), done = $('[data-quiz-done]', root);
    var opts = $$('.opt', root), bar = $('.bar', root);
    var total = data.questions.length;
    var state = { q: 0, answers: data.questions.map(function () { return null; }) };

    function score() { return state.answers.reduce(function (s, a) { return s + (a || 0); }, 0); }
    function band(s) { for (var i = 0; i < data.bands.length; i++) if (s >= data.bands[i].min) return data.bands[i]; return data.bands[data.bands.length - 1]; }

    function render() {
      var answered = state.answers.filter(function (a) { return a !== null; }).length;
      var question = data.questions[state.q];
      q('progress').textContent = data.progress.replace('{n}', state.q + 1).replace('{total}', total);
      q('area').textContent = question.area;
      q('question').textContent = question.text;
      bar.setAttribute('aria-valuenow', String(answered));
      q('bar').style.width = (answered * 100 / total) + '%';
      opts.forEach(function (o) {
        var on = state.answers[state.q] === Number(o.getAttribute('data-score'));
        o.classList.toggle('opt-on', on);
        o.setAttribute('aria-pressed', on ? 'true' : 'false');
      });
      q('back').disabled = state.q === 0;
    }

    function finish() {
      var s = score(), b = band(s), recs = [];
      data.questions.forEach(function (qq, k) {
        var a = state.answers[k];
        if (a !== null && a < data.top && qq.service && recs.indexOf(qq.service) < 0) recs.push(qq.service);
      });
      q('score').textContent = String(s);
      q('band').textContent = b.title;
      q('bandText').textContent = b.text;
      var row = q('recs');
      row.textContent = '';
      recs.forEach(function (n) { var c = doc.createElement('span'); c.className = 'chip'; c.textContent = n; row.appendChild(c); });
      q('recsBlock').hidden = recs.length === 0;
      run.hidden = true;
      done.hidden = false;
    }

    opts.forEach(function (o) {
      o.addEventListener('click', function () {
        state.answers[state.q] = Number(o.getAttribute('data-score'));
        if (state.q < total - 1) { state.q++; render(); } else { render(); finish(); }
      });
    });
    q('back').addEventListener('click', function () { if (state.q > 0) { state.q--; render(); } });
    q('restart').addEventListener('click', function () {
      state.q = 0;
      state.answers = data.questions.map(function () { return null; });
      done.hidden = true;
      run.hidden = false;
      render();
    });
    var discuss = q('discuss');
    if (discuss) discuss.addEventListener('click', function () {
      var s = score();
      var select = form.el && form.el.elements.service;
      form.prefill(select && select.value ? select.value : 'not-sure',
        data.prefill.replace('{score}', s).replace('{max}', data.max).replace('{band}', band(s).title), s);
    });
    render();
  }


  /* ---------- job application form (careers pages) ---------- */
  function applyForm() {
    var el = doc.getElementById('applyForm');
    if (!el) return;
    var messages = JSON.parse(el.getAttribute('data-messages') || '{}');
    var maxBytes = Number(el.getAttribute('data-max-bytes')) || 5242880;
    var summaryTemplate = el.getAttribute('data-error-summary') || '';
    var summary = $('[data-error-summary-box]', el);
    var sent = $('[data-sent]', el), failed = $('[data-failed]', el), button = $('.cform-submit', el), busy = false;
    var fields = { name: 'aName', email: 'aEmail', phone: 'aPhone', linkedIn: 'aLinkedIn', cv: 'aCv', message: 'aMsg', consent: 'aConsent' };
    var keyOf = { linkedin: 'linkedIn' };
    var order = ['name', 'email', 'phone', 'linkedIn', 'cv'];
    // the role's extra questions (q{id}): a text field, or a group of radio buttons / checkboxes
    var questions = $$('[data-q]', el).map(function (box) {
      var q = { name: box.getAttribute('data-q'), kind: box.getAttribute('data-kind'), required: box.getAttribute('data-required') === 'true',
        max: Number(box.getAttribute('data-max')) || 0, box: box };
      fields[q.name] = q.kind === 'text' ? $('.in', box).id : box.id;
      order.push(q.name);
      return q;
    });
    order.push('message', 'consent');

    function field(name) { return doc.getElementById(fields[name]); }
    function err(name) { return doc.getElementById('e' + fields[name]); }
    function inputs(name) { var f = field(name); return /^(INPUT|TEXTAREA|SELECT)$/.test(f.tagName) ? [f] : $$('input', f); }
    function clear(name) {
      inputs(name).forEach(function (i) { i.setAttribute('aria-invalid', 'false'); });
      var e = err(name); e.hidden = true; e.textContent = '';
    }

    // the form in steps (a role with many questions): one step shows at a time
    var steps = $$('[data-step]', el), at = 0, stepOf = {};
    var stepped = steps.length > 1, last = steps.length - 1;
    var back = $('[data-step-back]', el), next = $('[data-step-next]', el);
    function go(i, focus) {
      at = i;
      steps.forEach(function (s, k) { s.hidden = k !== i; });
      $('[data-steps-count]', el).textContent = (el.getAttribute('data-step-label') || '').replace('{n}', i + 1).replace('{total}', steps.length);
      $('[data-steps-bar]', el).style.width = ((i + 1) * 100 / steps.length) + '%';
      back.hidden = i === 0;
      next.hidden = i === last;
      button.hidden = i !== last;
      if (focus) {
        var top = el.getBoundingClientRect().top;
        if (top < 0) window.scrollBy(0, top - 16);
        var title = $('.fstep-title', steps[i]);
        if (title) title.focus({ preventScroll: true });
      }
    }
    // Next: only this step's fields are checked
    function forward() {
      var errs = validate(), mine = order.filter(function (name) { return stepOf[name] === at; }), here = {};
      mine.forEach(function (name) { if (errs[name]) here[name] = errs[name]; });
      if (show(here, mine)) return;
      go(at + 1, true);
    }
    // an error on another step: open the first step that has one
    function reveal(errs) {
      if (!stepped) return;
      for (var k = 0; k < order.length; k++) if (errs[order[k]]) { if (stepOf[order[k]] !== at) go(stepOf[order[k]], false); return; }
    }

    function validate() {
      var f = el.elements, e = {};
      if (f.name.value.trim().length < 2) e.name = messages.name;
      if (!validEmail(f.email.value)) e.email = messages.email;
      if (!validPhone(f.phone.value)) e.phone = messages.phone;
      if (f.linkedIn.value.trim() && !/^https:\/\/\S+$/.test(f.linkedIn.value.trim())) e.linkedIn = messages.linkedin;
      var file = f.cv.files && f.cv.files[0];
      if (!file) e.cv = messages.cv;
      else if (!/\.(pdf|docx?)$/i.test(file.name)) e.cv = messages.cvType;
      else if (file.size > maxBytes) e.cv = messages.cvSize;
      if (f.message.value.length > 3000) e.message = messages.message;
      if (!f.consent.checked) e.consent = messages.consent;
      questions.forEach(function (q) {
        if (q.kind === 'text') {
          var v = field(q.name).value.trim();
          if (q.required && !v) e[q.name] = messages.answer;
          else if (q.max && v.length > q.max) e[q.name] = messages.answerLong;
        } else if (q.required && !$$('input:checked', q.box).length) {
          e[q.name] = messages.answer;
        }
      });
      return e;
    }

    function show(errs, names) {
      var count = 0, first = null;
      (names || order).forEach(function (name) {
        if (errs[name]) {
          count++;
          if (!first) first = inputs(name)[0];
          inputs(name).forEach(function (i) { i.setAttribute('aria-invalid', 'true'); });
          err(name).textContent = errs[name];
          err(name).hidden = false;
        } else {
          clear(name);
        }
      });
      if (count) {
        $('strong', summary).textContent = summaryTemplate.replace('{count}', count);
        summary.hidden = false;
        setTimeout(function () { first.focus(); }, 30);
      } else {
        summary.hidden = true;
      }
      return count;
    }

    function done(box) { box.hidden = false; setTimeout(function () { box.focus(); }, 30); }

    order.forEach(function (name) {
      inputs(name).forEach(function (f) {
        f.addEventListener(f.type === 'checkbox' || f.type === 'radio' || f.type === 'file' ? 'change' : 'input', function () { clear(name); });
      });
    });
    if (stepped) {
      order.forEach(function (name) {
        var f = field(name);
        steps.forEach(function (s, k) { if (s.contains(f)) stepOf[name] = k; });
      });
      el.classList.add('is-steps');
      $('[data-steps-top]', el).hidden = false;
      back.addEventListener('click', function () { summary.hidden = true; go(at - 1, true); });
      next.addEventListener('click', forward);
      go(0, false);
    }

    el.addEventListener('submit', function (ev) {
      ev.preventDefault();
      if (busy) return;
      sent.hidden = true;
      failed.hidden = true;
      // Enter in a field before the last step moves on instead of sending
      if (stepped && at < last) { forward(); return; }
      var problems = validate();
      reveal(problems);
      if (show(problems)) return;

      busy = true;
      button.disabled = true;
      el.setAttribute('aria-busy', 'true');
      fetch(el.action, { method: 'POST', body: new FormData(el), credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
        .then(function (r) { return r.json().catch(function () { return {}; }).then(function (d) { return { status: r.status, data: d }; }); })
        .then(function (res) {
          if (res.status === 200 && res.data.ok) {
            el.reset();
            if (stepped) go(0, false);
            done(sent);
          } else if (res.status === 422 && res.data.errors) {
            var errs = {};
            Object.keys(res.data.errors).forEach(function (k) { errs[keyOf[k] || k] = res.data.errors[k]; });
            reveal(errs);
            show(errs);
          } else {
            if (res.data && res.data.message) $('strong', failed).textContent = res.data.message;
            done(failed);
          }
        })
        .catch(function () { done(failed); })
        .then(function () {
          busy = false;
          button.disabled = false;
          el.removeAttribute('aria-busy');
        });
    });
  }

  // news videos on YouTube: the player (youtube-nocookie) replaces the picture only when play is pressed
  function youTube() {
    document.querySelectorAll('[data-yt]').forEach(function (box) {
      var start = box.querySelector('.yt-start');
      if (!start) return;
      start.addEventListener('click', function (e) {
        e.preventDefault();
        var frame = document.createElement('iframe');
        frame.src = 'https://www.youtube-nocookie.com/embed/' + encodeURIComponent(box.getAttribute('data-yt')) + '?autoplay=1&rel=0';
        frame.title = box.getAttribute('data-yt-title') || 'YouTube';
        frame.allow = 'autoplay; encrypted-media; picture-in-picture; fullscreen';
        frame.allowFullscreen = true;
        frame.referrerPolicy = 'strict-origin-when-cross-origin';
        box.textContent = '';
        box.appendChild(frame);
        frame.focus();
      });
    });
  }

  // Why YelG slider: arrows, dots, swipe and arrow keys; turns by itself slowly unless the visitor asked
  // for less motion, paused it, or is pointing at / inside it.
  function whySlider() {
    var root = $('[data-slider]');
    if (!root) return;
    var slides = $$('.why-slide', root), dots = $$('[data-go]', root), track = $('.why-track', root);
    // Razor writes data-slider even when there is nothing to turn (one page, no published slides)
    if (slides.length < 2) return;
    var pause = $('[data-pause]', root), rtl = doc.documentElement.dir === 'rtl';
    var current = 0, timer = null, stopped = false, hold = false, DELAY = 8000;
    // Phones show one slide at a time at its own height, so turning by itself would move the page: no autoplay there.
    var wide = window.matchMedia('(min-width: 761px)');
    function auto() { return wide.matches && !reduced(); }

    function show(n, fromUser) {
      current = (n + slides.length) % slides.length;
      slides.forEach(function (s, i) {
        var on = i === current;
        s.classList.toggle('is-on', on);
        s.setAttribute('aria-hidden', on ? 'false' : 'true');
        s.inert = !on;
      });
      dots.forEach(function (d, i) { d.setAttribute('aria-current', i === current ? 'true' : 'false'); });
      if (fromUser) restart();
    }
    function stop() { if (timer) { clearInterval(timer); timer = null; } track.setAttribute('aria-live', 'polite'); }
    function restart() {
      stop();
      if (stopped || hold || !auto()) return;
      track.setAttribute('aria-live', 'off');
      timer = setInterval(function () { if (doc.visibilityState === 'visible') show(current + 1); }, DELAY);
    }

    $('[data-prev]', root).addEventListener('click', function () { show(current - 1, true); });
    $('[data-next]', root).addEventListener('click', function () { show(current + 1, true); });
    dots.forEach(function (d) { d.addEventListener('click', function () { show(+d.getAttribute('data-go'), true); }); });
    root.addEventListener('keydown', function (e) {
      if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight' || !e.target.closest('.why-ctrl')) return;
      var forward = (e.key === 'ArrowRight') !== rtl;
      show(current + (forward ? 1 : -1), true);
      e.preventDefault();
    });

    var x0 = null;
    track.addEventListener('pointerdown', function (e) { if (e.pointerType !== 'mouse') x0 = e.clientX; });
    track.addEventListener('pointerup', function (e) {
      if (x0 === null) return;
      var dx = e.clientX - x0; x0 = null;
      if (Math.abs(dx) < 40) return;
      show(current + ((dx < 0) !== rtl ? 1 : -1), true);
    });

    root.addEventListener('mouseenter', function () { hold = true; stop(); });
    root.addEventListener('mouseleave', function () { hold = false; restart(); });
    root.addEventListener('focusin', function () { hold = true; stop(); });
    root.addEventListener('focusout', function (e) { if (!root.contains(e.relatedTarget)) { hold = false; restart(); } });

    function syncPause() { if (pause) pause.hidden = !auto(); }
    if (wide.addEventListener) wide.addEventListener('change', function () { syncPause(); restart(); });
    syncPause();
    if (pause) {
      pause.addEventListener('click', function () {
        stopped = !stopped;
        pause.classList.toggle('is-paused', stopped);
        pause.setAttribute('aria-label', pause.getAttribute(stopped ? 'data-label-play' : 'data-label-pause'));
        if (stopped) stop(); else if (!hold) restart();
      });
    }
    show(0);
    restart();
  }

  // Client logos: a CSS strip; the button stops and restarts it (hover and focus pause it in CSS).
  function logoMarquee() {
    $$('[data-logo-marquee]').forEach(function (root) {
      var pause = $('[data-logo-pause]', root);
      if (!pause) return;
      pause.addEventListener('click', function () {
        var stopped = root.classList.toggle('is-paused');
        pause.classList.toggle('is-paused', stopped);
        pause.setAttribute('aria-label', pause.getAttribute(stopped ? 'data-label-play' : 'data-label-pause'));
      });
    });
  }

  menu();
  languageSwitch();
  whySlider();
  logoMarquee();
  youTube();
  consultForm();
  applyForm();
  services();
  purpose();
  selfCheck();
})();
