// MoP public board: keys come from GET /api/public/v1/board, a press sends POST /api/public/v1/actions/{id}.
// The page never sees or sends a command: the plugin runs the one the admin set for that id.
// The admin sets the defaults (columns, size, display mode, favorites, custom layout); a visitor's own changes
// are kept in this browser only and can be reset.
(function () {
  'use strict';

  const API = '/api/public/v1/';
  const STORAGE_KEY = 'mop_board_view';
  const REFRESH_MS = 30000;
  const COLUMN_CHOICES = ['auto', '4', '6', '8', '10', '12'];

  let board = null;        // last response
  let actions = [];
  let byId = new Map();
  let local = {};          // this visitor's overrides: columns, density, categoryColumns, favorites
  let activeTab = null;    // null until the first load picks one
  let lastJson = '';

  try {
    const cached = JSON.parse(localStorage.getItem(STORAGE_KEY) || 'null');
    if (cached && typeof cached === 'object') local = cached;
  } catch { /* private mode */ }

  const $ = (id) => document.getElementById(id);
  const deck = $('deckContainer');
  const layoutBox = $('layoutContainer');
  const tabs = $('categoryTabsNav');
  const search = $('globalSearch');

  function el(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
  }

  // effective view: the visitor's choice, else the board's default
  const view = {
    columns: () => local.columns || (board && board.columns) || 'auto',
    density: () => local.density || (board && board.density) || 'standard',
    categoryColumns: () => Object.assign({}, (board && board.categoryColumns) || {}, local.categoryColumns || {}),
    favorites: () => new Set((local.favorites || (board && board.favorites) || []).map(Number)),
  };

  function saveLocal() {
    try { localStorage.setItem(STORAGE_KEY, JSON.stringify(local)); } catch { /* ignore */ }
    $('resetViewBtn').hidden = Object.keys(local).length === 0;
  }

  // game icon -> XIVAPI asset (ui/icon/<folder>/<id>.tex)
  function iconUrl(iconId) {
    if (!iconId) return '';
    const pad = (n) => String(n).padStart(6, '0');
    return `https://v2.xivapi.com/api/asset?path=ui/icon/${pad(Math.floor(iconId / 1000) * 1000)}/${pad(iconId)}.tex&format=png`;
  }

  function setStatus(online, text) {
    const pill = $('statusPill');
    pill.className = 'status-pill ' + (online ? 'online' : 'offline');
    pill.querySelector('.status-text').textContent = text;
  }

  function categories() {
    const map = new Map();
    for (const a of actions) {
      if (!map.has(a.category)) map.set(a.category, []);
      map.get(a.category).push(a);
    }
    return map;
  }

  function hasLayout() {
    return Boolean(board && board.layout && board.layout.sections && board.layout.sections.length);
  }

  function renderKey(action) {
    const key = el('button', 'deck-key');
    key.type = 'button';
    key.dataset.id = action.id;
    key.dataset.name = action.name.toLowerCase();
    key.dataset.category = action.category.toLowerCase();
    key.title = action.name;

    const fav = el('span', 'fav-btn', '☆');
    fav.dataset.role = 'favorite';
    fav.title = 'Toggle favorite';
    key.appendChild(fav);

    const mode = (board && board.displayMode) || 'all';
    const url = mode === 'text_only' ? '' : iconUrl(action.iconId);
    if (url) {
      const wrap = el('div', 'key-icon-wrap');
      const img = el('img');
      img.src = url;
      img.alt = action.name;
      img.loading = 'lazy';
      img.decoding = 'async';
      const fallback = el('span', 'icon-fallback', action.name.slice(0, 2));
      fallback.style.display = 'none';
      img.onerror = () => { img.style.display = 'none'; fallback.style.display = 'flex'; };
      wrap.append(img, fallback);
      key.appendChild(wrap);
    } else {
      key.classList.add('text-only');
    }

    // a key always keeps some label: an icon-less key shows its name even when the admin hid text
    if (action.showText !== false || !url) key.appendChild(el('span', 'key-name', action.name));
    return key;
  }

  function columnsPicker(category, value) {
    const wrap = el('div', 'category-cols-picker');
    wrap.title = 'Columns for this category (only on this browser)';
    wrap.appendChild(el('span', '', 'Cols:'));
    const select = el('select', 'category-col-select');
    select.dataset.category = category;
    const inherit = el('option', '', `Inherit (${view.columns()})`);
    inherit.value = 'inherit';
    select.appendChild(inherit);
    for (const c of COLUMN_CHOICES.slice(1)) {
      const opt = el('option', '', c);
      opt.value = c;
      select.appendChild(opt);
    }
    select.value = value && value !== 'auto' ? value : 'inherit';
    wrap.appendChild(select);
    return wrap;
  }

  function renderTabs(cats) {
    tabs.replaceChildren();
    const addTab = (id, label, count) => {
      const btn = el('button', 'tab-btn' + (activeTab === id ? ' active' : ''));
      btn.dataset.tab = id;
      btn.appendChild(el('span', '', label));
      if (count !== undefined) btn.appendChild(el('span', 'badge', String(count)));
      tabs.appendChild(btn);
    };
    if (hasLayout()) addTab('layout', '🧩 Layout');
    addTab('all', 'All', actions.length);
    addTab('fav', '⭐ Favorites', [...view.favorites()].filter((id) => byId.has(id)).length);
    for (const [name, items] of cats) addTab(name.toLowerCase(), name, items.length);
  }

  function renderDeck(cats) {
    const catCols = view.categoryColumns();
    deck.replaceChildren();
    for (const [name, items] of cats) {
      const section = el('section', 'deck-category');
      section.dataset.category = name.toLowerCase();
      const header = el('div', 'category-header');
      const wrap = el('div', 'category-title-wrap');
      const count = el('span', 'category-count', `${items.length} items`);
      count.dataset.total = items.length;
      wrap.append(el('h2', '', name), count);
      header.append(wrap, columnsPicker(name, catCols[name]));
      const grid = el('div', 'emote-grid');
      grid.dataset.category = name;
      for (const action of items) grid.appendChild(renderKey(action));
      section.append(header, grid);
      deck.appendChild(section);
    }
  }

  // sections -> columns (relative widths) -> blocks (rows x cols) -> slots
  function renderLayout() {
    layoutBox.replaceChildren();
    if (!hasLayout()) return;
    for (const sec of board.layout.sections) {
      const section = el('section', 'layout-section');
      if (sec.title) {
        const header = el('div', 'category-header');
        const wrap = el('div', 'category-title-wrap');
        wrap.appendChild(el('h2', '', sec.title));
        header.appendChild(wrap);
        section.appendChild(header);
      }
      const columns = el('div', 'layout-columns');
      columns.style.setProperty('--layout-cols', sec.columns.map((c) => `${Number(c.width) || 1}fr`).join(' '));
      for (const col of sec.columns) {
        const column = el('div', 'layout-column');
        for (const blk of col.blocks) {
          const block = el('div', 'layout-block');
          if (blk.title) block.appendChild(el('div', 'layout-block-title', blk.title));
          const grid = el('div', 'layout-block-grid');
          grid.style.setProperty('--block-cols', String(Number(blk.cols) || 1));
          for (const id of blk.slots) {
            const action = id != null ? byId.get(Number(id)) : null;
            grid.appendChild(action ? renderKey(action) : el('div', 'layout-slot-empty'));
          }
          block.appendChild(grid);
          column.appendChild(block);
        }
        columns.appendChild(column);
      }
      section.appendChild(columns);
      layoutBox.appendChild(section);
    }
  }

  function render() {
    const cats = categories();
    if (activeTab === null) activeTab = hasLayout() && board.layout.defaultView ? 'layout' : 'all';
    if (activeTab === 'layout' && !hasLayout()) activeTab = 'all';

    renderTabs(cats);
    renderDeck(cats);
    renderLayout();

    $('activeCommandsCount').textContent = actions.length;
    applyLayout();
    applyFilters();
  }

  function applyLayout() {
    const body = document.body.classList;
    body.remove('density-compact', 'density-standard', 'density-large', 'mode-icon-only');
    body.add('density-' + view.density());
    if (board && board.displayMode === 'icon_only') body.add('mode-icon-only');

    $('quickDensitySelect').value = view.density();
    $('quickColsSelect').value = view.columns();

    const global = view.columns();
    const catCols = view.categoryColumns();
    deck.querySelectorAll('.emote-grid').forEach((grid) => {
      const own = catCols[grid.dataset.category];
      const effective = own && own !== 'auto' ? own : global;
      grid.className = 'emote-grid';
      if (/^\d+$/.test(effective)) grid.classList.add('cols-' + effective);
    });
    $('resetViewBtn').hidden = Object.keys(local).length === 0;
  }

  function applyFilters() {
    const query = search.value.trim().toLowerCase();
    const hasSearch = query.length > 0;
    $('searchClearBtn').classList.toggle('visible', hasSearch);

    // the layout tab shows the layout; typing a search falls back to the full deck
    const showLayout = activeTab === 'layout' && !hasSearch;
    layoutBox.hidden = !showLayout;
    deck.hidden = showLayout;

    const favorites = view.favorites();
    document.querySelectorAll('.deck-key').forEach((key) => {
      const isFav = favorites.has(Number(key.dataset.id));
      const fav = key.querySelector('[data-role="favorite"]');
      fav.classList.toggle('active', isFav);
      fav.textContent = isFav ? '★' : '☆';
    });

    let visible = 0;
    const perCategory = {};
    deck.querySelectorAll('.deck-key').forEach((key) => {
      const cat = key.dataset.category;
      const isFav = favorites.has(Number(key.dataset.id));
      const tab = activeTab === 'layout' ? 'all' : activeTab;
      const inTab = tab === 'all' || (tab === 'fav' ? isFav : cat === tab);
      const show = inTab && (!hasSearch || key.dataset.name.includes(query));
      key.hidden = !show;
      key.style.display = show ? '' : 'none';
      if (show) {
        visible++;
        perCategory[cat] = (perCategory[cat] || 0) + 1;
      }
    });

    deck.querySelectorAll('.deck-category').forEach((section) => {
      const n = perCategory[section.dataset.category] || 0;
      section.classList.toggle('hidden', n === 0);
      const count = section.querySelector('.category-count');
      count.textContent = hasSearch ? `${n} / ${count.dataset.total}` : `${count.dataset.total} items`;
    });

    $('emptyState').classList.toggle('visible', !showLayout && visible === 0);
    const bar = $('searchStatusBar');
    bar.classList.toggle('visible', hasSearch);
    if (hasSearch) $('searchStatusText').textContent = `Showing ${visible} item${visible === 1 ? '' : 's'} matching "${query}"`;
  }

  async function press(key) {
    key.classList.remove('failed');
    key.classList.add('pressing');
    setTimeout(() => key.classList.remove('pressing'), 120);
    try {
      const res = await fetch(API + 'actions/' + encodeURIComponent(key.dataset.id), { method: 'POST' });
      const data = await res.json().catch(() => ({}));
      // errors come as {code, message}
      if (!res.ok || !data.ok) throw new Error(data.message || `HTTP ${res.status}`);
      key.classList.remove('sent');
      void key.offsetWidth;
      key.classList.add('sent');
      setTimeout(() => key.classList.remove('sent'), 300);
    } catch (err) {
      key.classList.remove('sent');
      void key.offsetWidth;
      key.classList.add('failed');
      setTimeout(() => key.classList.remove('failed'), 400);
      console.warn('Action failed:', err.message);
      // the admin may have changed the board
      lastJson = '';
      load();
    }
  }

  async function load() {
    try {
      const res = await fetch(API + 'board', { cache: 'no-store' });
      if (res.status === 404) {
        board = null;
        actions = [];
        byId = new Map();
        setStatus(false, 'Board off');
        $('emptyTitle').textContent = 'The board is off';
        $('emptyText').textContent = 'Come back later.';
        lastJson = '';
        render();
        return;
      }
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      const text = await res.text();
      setStatus(true, 'Online');
      if (text === lastJson) return;
      lastJson = text;

      board = JSON.parse(text);
      actions = Array.isArray(board.actions) ? board.actions : [];
      byId = new Map(actions.map((a) => [Number(a.id), a]));
      document.title = board.title || 'MoP Board';
      $('boardTitle').textContent = board.title || 'MoP Board';
      $('emptyTitle').textContent = 'Nothing here';
      $('emptyText').textContent = 'Try a different search, or reset the filter.';
      render();
    } catch {
      setStatus(false, 'Offline');
    }
  }

  // events
  $('mainDeck').addEventListener('click', (e) => {
    const key = e.target.closest('.deck-key');
    if (!key) return;
    if (e.target.closest('[data-role="favorite"]')) {
      e.stopPropagation();
      const favorites = view.favorites();
      const id = Number(key.dataset.id);
      if (favorites.has(id)) favorites.delete(id); else favorites.add(id);
      local.favorites = [...favorites];
      saveLocal();
      renderTabs(categories());
      applyFilters();
      return;
    }
    press(key);
  });

  deck.addEventListener('change', (e) => {
    const select = e.target.closest('.category-col-select');
    if (!select) return;
    local.categoryColumns = Object.assign({}, local.categoryColumns || {});
    local.categoryColumns[select.dataset.category] = select.value === 'inherit' ? 'auto' : select.value;
    saveLocal();
    applyLayout();
  });

  tabs.addEventListener('click', (e) => {
    const btn = e.target.closest('.tab-btn');
    if (!btn) return;
    activeTab = btn.dataset.tab;
    tabs.querySelectorAll('.tab-btn').forEach((b) => b.classList.toggle('active', b === btn));
    applyFilters();
  });

  const clearSearch = () => { search.value = ''; applyFilters(); };
  search.addEventListener('input', applyFilters);
  search.addEventListener('keydown', (e) => { if (e.key === 'Escape') { clearSearch(); search.blur(); } });
  $('searchClearBtn').addEventListener('click', () => { clearSearch(); search.focus(); });
  $('clearFilterLink').addEventListener('click', clearSearch);

  $('quickColsSelect').addEventListener('change', (e) => { local.columns = e.target.value; saveLocal(); render(); });
  $('quickDensitySelect').addEventListener('change', (e) => { local.density = e.target.value; saveLocal(); applyLayout(); });
  $('resetViewBtn').addEventListener('click', () => { local = {}; saveLocal(); render(); });
  $('fullscreenBtn').addEventListener('click', () => {
    if (!document.fullscreenElement) document.documentElement.requestFullscreen().catch(() => {});
    else document.exitFullscreen().catch(() => {});
  });
  $('refreshBtn').addEventListener('click', () => { lastJson = ''; load(); });

  window.addEventListener('keydown', (e) => {
    if (e.key === '/' && document.activeElement !== search) {
      e.preventDefault();
      search.focus();
      search.select();
    }
  });

  load();
  setInterval(load, REFRESH_MS);
})();
