// TourV admin UI components (vanilla JS, no dependencies). Each component is a small init function; all colors come from
// CSS variables in tourv-tokens.css. Animations only touch transform/opacity so they stay at 60 fps on phones.
(function () {
  'use strict';
  const $$ = (sel, root) => Array.from((root || document).querySelectorAll(sel));
  const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  const icons = {
    ok: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path d="m8 12 3 3 5-6"/></svg>',
    err: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path d="M12 8v5M12 16h.01"/></svg>',
  };

  // ---- Toast (success state) ----
  function region() {
    let r = document.querySelector('.tv-toast-region');
    if (!r) { r = document.createElement('div'); r.className = 'tv-toast-region'; r.setAttribute('aria-live', 'polite'); document.body.appendChild(r); }
    return r;
  }
  function toast(message, opts) {
    const error = !!(opts && opts.error);
    const t = document.createElement('div');
    t.className = 'tv-toast ' + (error ? 'err' : 'ok');
    t.setAttribute('role', error ? 'alert' : 'status');
    t.innerHTML = icons[error ? 'err' : 'ok'];
    const text = document.createElement('span'); text.textContent = message; t.appendChild(text);
    const close = document.createElement('button'); close.type = 'button'; close.textContent = 'Đóng'; t.appendChild(close);
    const leave = () => { t.classList.add('leaving'); setTimeout(() => t.remove(), 220); };
    close.addEventListener('click', leave);
    region().appendChild(t);
    setTimeout(leave, error ? 7000 : 4000);
  }
  function initFlash() {
    $$('[data-tv-flash]').forEach(el => { toast(el.textContent.trim(), { error: el.dataset.tvFlash === 'error' }); el.remove(); });
  }

  // ---- KPI count-up ----
  function initCountUp() {
    const fmt = new Intl.NumberFormat('vi-VN');
    $$('[data-count]').forEach(el => {
      const target = Number(el.dataset.count);
      if (!Number.isFinite(target)) return;
      if (reduceMotion || target === 0) { el.textContent = fmt.format(target); return; }
      const start = performance.now(), dur = 700;
      const step = now => {
        const p = Math.min(1, (now - start) / dur), eased = 1 - Math.pow(1 - p, 3);
        el.textContent = fmt.format(Math.round(target * eased));
        if (p < 1) requestAnimationFrame(step);
      };
      requestAnimationFrame(step);
    });
  }

  // ---- Tabs with a sliding indicator ----
  function initTabs() {
    $$('.nav-tabs, .nav-pills').forEach(nav => {
      const bar = document.createElement('span'); bar.className = 'tv-tab-indicator'; nav.appendChild(bar);
      const move = (link, animate) => {
        if (!link) return;
        if (!animate) bar.style.transition = 'none';
        bar.style.width = link.offsetWidth + 'px';
        bar.style.transform = 'translateX(' + link.offsetLeft + 'px)';
        if (!animate) { bar.getBoundingClientRect(); bar.style.transition = ''; }
      };
      const active = nav.querySelector('.nav-link.active');
      move(active, false);
      if (active) nav.scrollLeft = Math.max(0, active.offsetLeft - (nav.clientWidth - active.offsetWidth) / 2);
      $$('.nav-link', nav).forEach(l => l.addEventListener('click', () => {
        $$('.nav-link', nav).forEach(x => x.classList.toggle('active', x === l));
        move(l, true);
      }));
      window.addEventListener('resize', () => move(nav.querySelector('.nav-link.active'), false));
    });
  }

  // ---- Button loading state on submit ----
  function initLoadingButtons() {
    document.addEventListener('submit', e => {
      const form = e.target;
      if (!(form instanceof HTMLFormElement) || form.hasAttribute('data-no-loading')) return;
      setTimeout(() => {
        if (e.defaultPrevented) return;
        if (window.jQuery && jQuery(form).data('validator') && !jQuery(form).valid()) return;
        const btn = e.submitter || form.querySelector('[type=submit]');
        if (btn) { btn.classList.add('is-loading'); btn.setAttribute('aria-busy', 'true'); }
      }, 0);
    });
    // Back/forward cache: a restored page must not keep spinning buttons.
    window.addEventListener('pageshow', e => e.persisted && $('.is-loading').forEach(b => { b.classList.remove('is-loading'); b.removeAttribute('aria-busy'); }));
  }

  // ---- Data table: card list on phones, sorting, optional search + paging ----
  const parseCell = s => {
    const t = s.replace(/\s+/g, ' ').trim();
    const n = t.replace(/[.\s]/g, '').replace(',', '.').replace(/[^\d.-]/g, '');
    if (/^-?\d+(\.\d+)?$/.test(n) && /\d/.test(t) && !/[a-zà-ỹ]{3,}/i.test(t)) return { n: Number(n), t };
    const d = t.match(/^(\d{1,2})\/(\d{1,2})(?:\/(\d{4}))?/);
    if (d) return { n: Number(d[3] || 0) * 10000 + Number(d[2]) * 100 + Number(d[1]), t };
    return { n: null, t: t.toLowerCase() };
  };
  const norm = s => s.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/gi, 'd').toLowerCase();
  function initTables() {
    $$('main table.table').forEach(table => {
      const heads = $$('thead th', table).map(th => th.textContent.replace(/\s+/g, ' ').trim());
      const body = table.tBodies[0];
      if (!body) return;
      if (!table.hasAttribute('data-no-cards')) {
        table.classList.add('tv-cards');
        $$('tr', body).forEach(tr => {
          let col = 0;
          Array.from(tr.cells).forEach(td => { if (!td.hasAttribute('data-label')) td.setAttribute('data-label', td.colSpan > 1 ? '' : (heads[col] || '')); col += td.colSpan; });
        });
      }
      const rows = () => Array.from(body.rows).filter(r => r.cells.length === heads.length);
      const serverPaged = !!document.querySelector('[data-server-pager]') && !table.hasAttribute('data-sort-page');
      if (rows().length > 1 && !serverPaged && !table.hasAttribute('data-no-sort')) {
        $$('thead th', table).forEach((th, i) => {
          if (!heads[i] || th.hasAttribute('data-no-sort')) return;
          th.setAttribute('data-sortable', ''); th.tabIndex = 0;
          const sort = () => {
            const dir = th.getAttribute('aria-sort') === 'ascending' ? 'descending' : 'ascending';
            $$('thead th', table).forEach(x => x.removeAttribute('aria-sort'));
            th.setAttribute('aria-sort', dir);
            const sorted = rows().sort((a, b) => {
              const x = parseCell(a.cells[i].textContent), y = parseCell(b.cells[i].textContent);
              const c = x.n !== null && y.n !== null ? x.n - y.n : x.t.localeCompare(y.t, 'vi');
              return dir === 'ascending' ? c : -c;
            });
            sorted.forEach(r => body.appendChild(r));
            if (table._tvRender) table._tvRender();
          };
          th.addEventListener('click', sort);
          th.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); sort(); } });
        });
      }
      const size = Number(table.dataset.pageSize || 0);
      if (!table.hasAttribute('data-search') && !size) return;
      // Search box (instant, accent-insensitive) and client paging.
      let page = 1, query = '';
      const tools = document.createElement('div'); tools.className = 'tv-table-tools';
      if (table.hasAttribute('data-search')) {
        const input = document.createElement('input');
        input.type = 'search'; input.className = 'form-control'; input.placeholder = table.dataset.search || 'Tìm trong bảng';
        input.setAttribute('aria-label', input.placeholder);
        input.addEventListener('input', () => { query = norm(input.value.trim()); page = 1; render(); });
        tools.appendChild(input);
      }
      table.parentNode.insertBefore(tools, table);
      const pager = document.createElement('div'); pager.className = 'tv-table-pager';
      table.parentNode.insertBefore(pager, table.nextSibling);
      const empty = document.createElement('div'); empty.className = 'tv-empty'; empty.hidden = true;
      empty.innerHTML = '<p>Không có dòng nào khớp từ khóa.</p>';
      table.parentNode.insertBefore(empty, pager);
      function render() {
        const match = rows().filter(r => !query || norm(r.textContent).includes(query));
        const pages = size ? Math.max(1, Math.ceil(match.length / size)) : 1;
        page = Math.min(page, pages);
        rows().forEach(r => { r.hidden = true; });
        match.forEach((r, i) => { r.hidden = size ? (i < (page - 1) * size || i >= page * size) : false; });
        empty.hidden = match.length > 0;
        pager.innerHTML = '';
        const info = document.createElement('span'); info.textContent = match.length + ' dòng' + (size ? ' · trang ' + page + '/' + pages : '');
        pager.appendChild(info);
        if (size && pages > 1) {
          const nav = document.createElement('div'); nav.className = 'btn-group';
          [['‹ Trước', page - 1, page <= 1], ['Sau ›', page + 1, page >= pages]].forEach(([label, to, off]) => {
            const b = document.createElement('button'); b.type = 'button'; b.className = 'btn btn-sm btn-outline-secondary'; b.textContent = label; b.disabled = off;
            b.addEventListener('click', () => { page = to; render(); }); nav.appendChild(b);
          });
          pager.appendChild(nav);
        }
      }
      table._tvRender = render;
      render();
    });
  }

  // ---- Form input: validate while typing ----
  function initLiveValidation() {
    document.addEventListener('input', e => {
      const el = e.target;
      if (!(el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement || el instanceof HTMLSelectElement) || !el.form) return;
      if (window.jQuery && jQuery(el.form).data('validator')) { jQuery(el).valid(); return; }
      if (!el.willValidate || (!el.required && !el.pattern && !el.maxLength && el.type !== 'email' && el.type !== 'url' && el.type !== 'number')) return;
      const ok = el.checkValidity();
      el.classList.toggle('is-invalid', !ok);
      el.classList.toggle('is-valid', ok && el.value !== '');
      let msg = el.parentElement.querySelector(':scope > .tv-field-msg');
      if (!ok) {
        if (!msg) { msg = document.createElement('div'); msg.className = 'tv-field-msg'; el.insertAdjacentElement('afterend', msg); }
        msg.textContent = el.dataset.msg || el.validationMessage;
      } else if (msg) msg.remove();
    });
  }

  // ---- Drawer (slides up on phones, from the right on desktop) ----
  function initDrawers() {
    let backdrop = null, current = null, opener = null;
    const close = () => {
      if (!current) return;
      current.classList.remove('open'); backdrop.classList.remove('open');
      current.setAttribute('aria-hidden', 'true'); document.body.style.overflow = '';
      if (opener) opener.focus();
      current = null;
    };
    $$('[data-tv-drawer-open]').forEach(btn => btn.addEventListener('click', () => {
      const d = document.getElementById(btn.dataset.tvDrawerOpen);
      if (!d) return;
      if (!backdrop) { backdrop = document.createElement('div'); backdrop.className = 'tv-backdrop'; backdrop.addEventListener('click', close); document.body.appendChild(backdrop); }
      opener = btn; current = d;
      d.classList.add('open'); backdrop.classList.add('open'); d.setAttribute('aria-hidden', 'false'); document.body.style.overflow = 'hidden';
      const first = d.querySelector('a, button'); if (first) first.focus();
    }));
    $$('[data-tv-drawer-close]').forEach(b => b.addEventListener('click', close));
    document.addEventListener('keydown', e => { if (e.key === 'Escape') close(); });
  }

  // ---- Chart loading (skeleton) and error state ----
  function chartsReady(render) {
    const boxes = $$('.chart-box');
    if (!window.Chart) {
      boxes.forEach(b => {
        b.innerHTML = '<div class="tv-empty tv-error"><div class="tv-empty-icon">' + icons.err + '</div><h3>Chưa tải được biểu đồ</h3>' +
          '<p>Thư viện biểu đồ không tải được. Kiểm tra kết nối rồi thử lại.</p><button type="button" class="btn btn-outline-secondary" onclick="location.reload()">Thử lại</button></div>';
        b.style.height = 'auto';
      });
      return;
    }
    render();
    boxes.forEach(b => $$('.tv-skeleton', b).forEach(s => s.remove()));
  }

  window.TourV = { toast, chartsReady };
  document.addEventListener('DOMContentLoaded', () => {
    initFlash(); initCountUp(); initTabs(); initLoadingButtons(); initTables(); initLiveValidation(); initDrawers();
  });
})();
