(() => {
    const state = {
        deviceTypes: [],
        devices: [],
        activeFilter: 'ALL',
        selectedTypeForAdd: null,
        sliderTimers: new Map()
    };

    const TYPE_META = {
        AC: { accent: '#38bdf8', glow: 'rgba(56, 189, 248, 0.26)', defaultVal: 22 },
        TV: { accent: '#818cf8', glow: 'rgba(129, 140, 248, 0.26)', defaultVal: 35 },
        BalconyDoor: { accent: '#34d399', glow: 'rgba(52, 211, 153, 0.24)', defaultVal: 0 },
        SmartLight: { accent: '#fbbf24', glow: 'rgba(251, 191, 36, 0.28)', defaultVal: 75 },
        SmartWindow: { accent: '#60a5fa', glow: 'rgba(96, 165, 250, 0.26)', defaultVal: 30 }
    };

    // DOM Elements
    const devicesGrid = document.getElementById('devicesGrid');
    const emptyState = document.getElementById('emptyState');
    const filterBar = document.getElementById('filterBar');
    const statTotal = document.getElementById('statTotal');
    const statActive = document.getElementById('statActive');
    const statStandby = document.getElementById('statStandby');
    const statClock = document.getElementById('statClock');
    const apiStatusDot = document.getElementById('apiStatusDot');
    const apiStatusText = document.getElementById('apiStatusText');
    const allOffBtn = document.getElementById('allOffBtn');

    // Modal Elements
    const addModalBackdrop = document.getElementById('addModalBackdrop');
    const openAddModalBtn = document.getElementById('openAddModalBtn');
    const emptyAddBtn = document.getElementById('emptyAddBtn');
    const closeAddModalBtn = document.getElementById('closeAddModalBtn');
    const cancelAddModalBtn = document.getElementById('cancelAddModalBtn');
    const addDeviceForm = document.getElementById('addDeviceForm');
    const deviceNameInput = document.getElementById('deviceNameInput');
    const typePickerGrid = document.getElementById('typePickerGrid');
    const initialSettingLabel = document.getElementById('initialSettingLabel');
    const initialSettingSlider = document.getElementById('initialSettingSlider');
    const initialSettingReadout = document.getElementById('initialSettingReadout');
    const initialSettingMin = document.getElementById('initialSettingMin');
    const initialSettingMax = document.getElementById('initialSettingMax');
    const formError = document.getElementById('formError');
    const toastContainer = document.getElementById('toastContainer');

    // ==================== API Helper ====================
    async function apiRequest(url, options = {}) {
        const res = await fetch(url, {
            headers: { 'Content-Type': 'application/json', ...(options.headers || {}) },
            ...options
        });

        if (res.status === 204) return null;
        const data = await res.json().catch(() => null);

        if (!res.ok) {
            throw new Error(data?.error || `Request failed (${res.status})`);
        }

        return data;
    }

    // ==================== Init ====================
    async function init() {
        startClock();
        bindEvents();

        try {
            const [types, devices] = await Promise.all([
                apiRequest('/api/device-types'),
                apiRequest('/api/devices')
            ]);

            state.deviceTypes = types;
            state.devices = devices;
            state.selectedTypeForAdd = types[0] || null;

            setOnlineStatus(true);
            renderTypePicker();
            renderFilters();
            renderStats();
            renderDevices();
        } catch (err) {
            setOnlineStatus(false);
            showToast(`Could not reach SmartHome API: ${err.message}`, 'error');
        }
    }

    function setOnlineStatus(online) {
        apiStatusDot.classList.toggle('offline', !online);
        apiStatusText.textContent = online ? 'Connected to SQLite Hub' : 'Disconnected from API';
    }

    function startClock() {
        const update = () => {
            const now = new Date();
            statClock.textContent = now.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
        };
        update();
        setInterval(update, 10000);
    }

    // ==================== Dynamic Accent Helper ====================
    function getDeviceTheme(device) {
        if (device.deviceType === 'AC') {
            // Smoothly shift from icy cyan (16°C) to warm amber (30°C)
            const t = (device.settingValue - device.minSetting) / (device.maxSetting - device.minSetting);
            if (t < 0.45) return { accent: '#38bdf8', glow: 'rgba(56, 189, 248, 0.28)' };
            if (t < 0.75) return { accent: '#2dd4bf', glow: 'rgba(45, 212, 191, 0.26)' };
            return { accent: '#f59e0b', glow: 'rgba(245, 158, 11, 0.28)' };
        }
        return TYPE_META[device.deviceType] || { accent: '#38bdf8', glow: 'rgba(56, 189, 248, 0.24)' };
    }

    // ==================== Animated SVG Renderers ====================
    function renderDeviceVisual(device) {
        const pct = (device.settingValue - device.minSetting) / Math.max(1, device.maxSetting - device.minSetting);
        const accent = getDeviceTheme(device).accent;

        switch (device.deviceType) {
            case 'AC': {
                const fanSpeed = (0.7 + (1 - pct) * 2.0).toFixed(2);
                return `
                    <svg viewBox="0 0 84 84" fill="none" class="svg-ac" style="--fan-speed:${fanSpeed}s">
                        <circle class="ac-ring" cx="42" cy="42" r="34" stroke="${device.isOn ? accent : '#334155'}" stroke-width="2" opacity="${device.isOn ? 0.55 : 0.35}" stroke-dasharray="6 4"/>
                        <circle class="ac-inner-ring" cx="42" cy="42" r="28" fill="rgba(15,23,42,0.7)" stroke="${device.isOn ? accent : '#475569'}" stroke-width="1.5"/>
                        <g class="ac-blades" fill="${device.isOn ? accent : '#64748b'}">
                            <path d="M42 42 C38 24, 48 16, 52 24 C55 30, 48 38, 42 42Z" opacity="0.92"/>
                            <path d="M42 42 C60 38, 68 48, 60 52 C54 55, 46 48, 42 42Z" opacity="0.92"/>
                            <path d="M42 42 C46 60, 36 68, 32 60 C29 54, 36 46, 42 42Z" opacity="0.92"/>
                            <path d="M42 42 C24 46, 16 36, 24 32 C30 29, 38 36, 42 42Z" opacity="0.92"/>
                        </g>
                        <circle class="ac-hub" cx="42" cy="42" r="6" fill="#0f172a" stroke="${device.isOn ? accent : '#64748b'}" stroke-width="2"/>
                    </svg>`;
            }
            case 'TV': {
                const mults = [0.55, 0.95, 0.75, 1.0, 0.65];
                const bars = mults.map((mult, idx) => {
                    const scale = device.isOn ? Math.max(0.12, pct * mult).toFixed(2) : '0.12';
                    const x = 22 + idx * 9;
                    return `<rect class="tv-bar" data-mult="${mult}" x="${x}" y="24" width="5" height="24" rx="2.5" fill="${device.isOn ? accent : '#475569'}" style="--eq-scale:${scale}; transform: scaleY(${scale});"/>`;
                }).join('');
                return `
                    <svg viewBox="0 0 84 84" fill="none" class="svg-tv">
                        <rect class="tv-bezel" x="10" y="14" width="64" height="44" rx="8" fill="rgba(15,23,42,0.85)" stroke="${device.isOn ? accent : '#475569'}" stroke-width="2"/>
                        <rect class="tv-screen" x="14" y="18" width="56" height="36" rx="4" fill="${device.isOn ? 'rgba(129,140,248,0.12)' : 'rgba(15,23,42,0.9)'}"/>
                        <g>${bars}</g>
                        <path class="tv-stand" d="M32 66h20M42 58v8" stroke="${device.isOn ? accent : '#475569'}" stroke-width="2.5" stroke-linecap="round"/>
                    </svg>`;
            }
            case 'BalconyDoor': {
                const shift = (pct * 18).toFixed(1);
                return `
                    <svg viewBox="0 0 84 84" fill="none" class="svg-door">
                        <defs>
                            <clipPath id="doorClip-${cssSafeId(device.name)}">
                                <rect x="14" y="12" width="56" height="60" rx="5"/>
                            </clipPath>
                        </defs>
                        <g class="balcony-sky" clip-path="url(#doorClip-${cssSafeId(device.name)})" opacity="${(0.25 + pct * 0.75).toFixed(2)}">
                            <rect class="balcony-sky-bg" x="14" y="12" width="56" height="60" fill="${device.isOn ? 'rgba(16, 185, 129, 0.16)' : 'rgba(15, 23, 42, 0.7)'}"/>
                            <circle class="balcony-moon" cx="42" cy="28" r="5" fill="${device.isOn ? '#34d399' : '#64748b'}" opacity="0.75"/>
                            <circle cx="32" cy="22" r="1.3" fill="#e2e8f0" opacity="0.7"/>
                            <circle cx="53" cy="24" r="1.5" fill="#e2e8f0" opacity="0.6"/>
                            <path d="M14 56h56M24 56v16M36 56v16M48 56v16M60 56v16" stroke="#334155" stroke-width="1.4"/>
                        </g>
                        <g clip-path="url(#doorClip-${cssSafeId(device.name)})">
                            <g class="door-panel-left" style="transform: translateX(-${shift}px)">
                                <rect class="door-stroke" x="14" y="12" width="28" height="60" fill="rgba(30,41,59,0.85)" stroke="${device.isOn ? accent : '#64748b'}" stroke-width="1.8"/>
                                <line class="door-handle" x1="37" y1="38" x2="37" y2="48" stroke="${device.isOn ? accent : '#94a3b8'}" stroke-width="2" stroke-linecap="round"/>
                            </g>
                            <g class="door-panel-right" style="transform: translateX(${shift}px)">
                                <rect class="door-stroke" x="42" y="12" width="28" height="60" fill="rgba(30,41,59,0.85)" stroke="${device.isOn ? accent : '#64748b'}" stroke-width="1.8"/>
                                <line class="door-handle" x1="47" y1="38" x2="47" y2="48" stroke="${device.isOn ? accent : '#94a3b8'}" stroke-width="2" stroke-linecap="round"/>
                            </g>
                        </g>
                        <rect class="door-frame" x="14" y="12" width="56" height="60" rx="5" stroke="${device.isOn ? accent : '#475569'}" stroke-width="2"/>
                    </svg>`;
            }
            case 'SmartLight': {
                const glowOpacity = device.isOn ? (0.15 + pct * 0.85).toFixed(2) : '0';
                const lightScale = (0.72 + pct * 0.35).toFixed(2);
                return `
                    <svg viewBox="0 0 84 84" fill="none" class="svg-light">
                        <circle class="light-halo" cx="42" cy="36" r="28" fill="rgba(251,191,36,0.28)" opacity="${glowOpacity}" style="--light-scale:${lightScale}; transform:scale(${lightScale});"/>
                        <g class="light-rays" stroke="${accent}" stroke-width="2" stroke-linecap="round" opacity="${glowOpacity}">
                            <line x1="42" y1="6" x2="42" y2="12"/>
                            <line x1="18" y1="16" x2="22" y2="20"/>
                            <line x1="66" y1="16" x2="62" y2="20"/>
                            <line x1="12" y1="36" x2="18" y2="36"/>
                            <line x1="72" y1="36" x2="66" y2="36"/>
                        </g>
                        <path class="light-bulb" d="M29 36a13 13 0 1126 0c0 5-3 8.5-5 12H34c-2-3.5-5-7-5-12Z"
                              fill="${device.isOn ? `rgba(251, 191, 36, ${(0.2 + pct * 0.75).toFixed(2)})` : 'rgba(30,41,59,0.75)'}"
                              stroke="${device.isOn ? accent : '#64748b'}" stroke-width="2"/>
                        <rect x="35" y="51" width="14" height="5" rx="2" fill="#475569"/>
                        <rect x="37" y="58" width="10" height="4" rx="2" fill="#334155"/>
                    </svg>`;
            }
            case 'SmartWindow': {
                const tiltDeg = -(pct * 42).toFixed(1);
                const breezy = device.isOn && device.settingValue > 0;
                return `
                    <svg viewBox="0 0 84 84" fill="none" class="svg-window">
                        <rect class="window-frame" x="18" y="14" width="48" height="54" rx="4" stroke="${device.isOn ? accent : '#475569'}" stroke-width="2" fill="rgba(15,23,42,0.5)"/>
                        <g class="window-sash" style="transform: perspective(140px) rotateX(${tiltDeg}deg)">
                            <rect class="window-pane" x="21" y="17" width="42" height="48" rx="2" fill="${device.isOn ? 'rgba(96,165,250,0.18)' : 'rgba(30,41,59,0.7)'}" stroke="${device.isOn ? accent : '#64748b'}" stroke-width="1.6"/>
                            <line class="window-mullion" x1="42" y1="17" x2="42" y2="65" stroke="${device.isOn ? accent : '#64748b'}" stroke-width="1.3" opacity="0.65"/>
                            <line class="window-mullion" x1="21" y1="41" x2="63" y2="41" stroke="${device.isOn ? accent : '#64748b'}" stroke-width="1.3" opacity="0.65"/>
                        </g>
                        <path class="breeze-line ${breezy ? 'active' : ''}" d="M8 28 Q 26 22, 42 28" stroke="#93c5fd" stroke-width="2" stroke-linecap="round"/>
                        <path class="breeze-line ${breezy ? 'active' : ''}" d="M12 40 Q 30 34, 48 40" stroke="#93c5fd" stroke-width="2" stroke-linecap="round"/>
                    </svg>`;
            }
            default:
                return `<svg viewBox="0 0 84 84"><circle cx="42" cy="42" r="22" stroke="${accent}" stroke-width="2" fill="none"/></svg>`;
        }
    }

    function updateDeviceVisualInPlace(card, device) {
        const pct = (device.settingValue - device.minSetting) / Math.max(1, device.maxSetting - device.minSetting);
        const accent = getDeviceTheme(device).accent;

        switch (device.deviceType) {
            case 'AC': {
                const svg = card.querySelector('.svg-ac');
                if (svg) svg.style.setProperty('--fan-speed', `${(0.7 + (1 - pct) * 2.0).toFixed(2)}s`);
                const ring = card.querySelector('.ac-ring');
                if (ring) {
                    ring.setAttribute('stroke', device.isOn ? accent : '#334155');
                    ring.setAttribute('opacity', device.isOn ? '0.55' : '0.35');
                }
                const inner = card.querySelector('.ac-inner-ring');
                if (inner) inner.setAttribute('stroke', device.isOn ? accent : '#475569');
                const blades = card.querySelector('.ac-blades');
                if (blades) blades.setAttribute('fill', device.isOn ? accent : '#64748b');
                const hub = card.querySelector('.ac-hub');
                if (hub) hub.setAttribute('stroke', device.isOn ? accent : '#64748b');
                break;
            }
            case 'TV': {
                card.querySelector('.tv-bezel')?.setAttribute('stroke', device.isOn ? accent : '#475569');
                card.querySelector('.tv-screen')?.setAttribute('fill', device.isOn ? 'rgba(129,140,248,0.12)' : 'rgba(15,23,42,0.9)');
                card.querySelector('.tv-stand')?.setAttribute('stroke', device.isOn ? accent : '#475569');
                card.querySelectorAll('.tv-bar').forEach(bar => {
                    const mult = Number(bar.dataset.mult || 1);
                    const scale = device.isOn ? Math.max(0.12, pct * mult).toFixed(2) : '0.12';
                    bar.setAttribute('fill', device.isOn ? accent : '#475569');
                    bar.style.setProperty('--eq-scale', scale);
                    bar.style.transform = `scaleY(${scale})`;
                });
                break;
            }
            case 'BalconyDoor': {
                const shift = (pct * 18).toFixed(1);
                const left = card.querySelector('.door-panel-left');
                const right = card.querySelector('.door-panel-right');
                if (left) left.style.transform = `translateX(-${shift}px)`;
                if (right) right.style.transform = `translateX(${shift}px)`;
                card.querySelector('.balcony-sky')?.setAttribute('opacity', (0.25 + pct * 0.75).toFixed(2));
                card.querySelector('.balcony-sky-bg')?.setAttribute('fill', device.isOn ? 'rgba(16, 185, 129, 0.16)' : 'rgba(15, 23, 42, 0.7)');
                card.querySelector('.balcony-moon')?.setAttribute('fill', device.isOn ? '#34d399' : '#64748b');
                card.querySelectorAll('.door-stroke').forEach(el => el.setAttribute('stroke', device.isOn ? accent : '#64748b'));
                card.querySelectorAll('.door-handle').forEach(el => el.setAttribute('stroke', device.isOn ? accent : '#94a3b8'));
                card.querySelector('.door-frame')?.setAttribute('stroke', device.isOn ? accent : '#475569');
                break;
            }
            case 'SmartLight': {
                const glowOpacity = device.isOn ? (0.15 + pct * 0.85).toFixed(2) : '0';
                const lightScale = (0.72 + pct * 0.35).toFixed(2);
                const halo = card.querySelector('.light-halo');
                if (halo) {
                    halo.setAttribute('opacity', glowOpacity);
                    halo.style.setProperty('--light-scale', lightScale);
                    halo.style.transform = `scale(${lightScale})`;
                }
                card.querySelector('.light-rays')?.setAttribute('opacity', glowOpacity);
                const bulb = card.querySelector('.light-bulb');
                if (bulb) {
                    bulb.setAttribute('fill', device.isOn ? `rgba(251, 191, 36, ${(0.2 + pct * 0.75).toFixed(2)})` : 'rgba(30,41,59,0.75)');
                    bulb.setAttribute('stroke', device.isOn ? accent : '#64748b');
                }
                break;
            }
            case 'SmartWindow': {
                const tiltDeg = -(pct * 42).toFixed(1);
                const breezy = device.isOn && device.settingValue > 0;
                const sash = card.querySelector('.window-sash');
                if (sash) sash.style.transform = `perspective(140px) rotateX(${tiltDeg}deg)`;
                card.querySelector('.window-frame')?.setAttribute('stroke', device.isOn ? accent : '#475569');
                const pane = card.querySelector('.window-pane');
                if (pane) {
                    pane.setAttribute('fill', device.isOn ? 'rgba(96,165,250,0.18)' : 'rgba(30,41,59,0.7)');
                    pane.setAttribute('stroke', device.isOn ? accent : '#64748b');
                }
                card.querySelectorAll('.window-mullion').forEach(el => el.setAttribute('stroke', device.isOn ? accent : '#64748b'));
                card.querySelectorAll('.breeze-line').forEach(el => el.classList.toggle('active', breezy));
                break;
            }
        }
    }

    function cssSafeId(str) {
        return str.replace(/[^a-zA-Z0-9_-]/g, '_');
    }

    // ==================== Renderers ====================
    function renderStats() {
        const total = state.devices.length;
        const active = state.devices.filter(d => d.isOn).length;
        statTotal.textContent = total;
        statActive.textContent = active;
        statStandby.textContent = total - active;
        allOffBtn.disabled = active === 0;
        allOffBtn.style.opacity = active === 0 ? '0.5' : '1';
    }

    function renderFilters() {
        const counts = { ALL: state.devices.length };
        for (const t of state.deviceTypes) {
            counts[t.typeName] = state.devices.filter(d => d.deviceType === t.typeName).length;
        }

        const chips = [
            { key: 'ALL', label: 'All Devices', count: counts.ALL },
            ...state.deviceTypes.map(t => ({ key: t.typeName, label: t.typeName, count: counts[t.typeName] || 0 }))
        ];

        filterBar.innerHTML = chips.map(c => `
            <button type="button" class="filter-chip ${state.activeFilter === c.key ? 'active' : ''}" data-filter="${escapeHtml(c.key)}">
                <span>${escapeHtml(c.label)}</span>
                <span class="chip-count">${c.count}</span>
            </button>
        `).join('');
    }

    function renderDevices() {
        const filtered = state.activeFilter === 'ALL'
            ? state.devices
            : state.devices.filter(d => d.deviceType === state.activeFilter);

        if (state.devices.length === 0) {
            devicesGrid.innerHTML = '';
            emptyState.classList.remove('hidden');
            return;
        }

        emptyState.classList.add('hidden');

        if (filtered.length === 0) {
            devicesGrid.innerHTML = `
                <div class="empty-state" style="grid-column: 1 / -1; margin: 16px auto;">
                    <h2>No ${escapeHtml(state.activeFilter)} devices</h2>
                    <p>Click "Add Device" to register a new ${escapeHtml(state.activeFilter)}.</p>
                </div>`;
            return;
        }

        devicesGrid.innerHTML = filtered.map((device, index) => buildCardHtml(device, index)).join('');
    }

    function buildCardHtml(device, index) {
        const theme = getDeviceTheme(device);
        const pct = ((device.settingValue - device.minSetting) / Math.max(1, device.maxSetting - device.minSetting)) * 100;

        return `
            <article class="device-card ${device.isOn ? 'is-on' : ''}"
                     data-name="${escapeHtml(device.name)}"
                     style="--card-accent:${theme.accent}; --card-glow:${theme.glow}; animation-delay:${Math.min(index * 45, 280)}ms">
                <div class="card-top">
                    <div class="card-title-group">
                        <h3 class="card-name" title="${escapeHtml(device.name)}">${escapeHtml(device.name)}</h3>
                        <div class="card-type-badge">
                            <span class="card-state-dot"></span>
                            <span>${escapeHtml(device.deviceType)} · ${device.isOn ? 'ON' : 'OFF'}</span>
                        </div>
                    </div>
                    <div class="card-top-controls">
                        <button type="button" class="power-switch" data-action="toggle" aria-label="Toggle ${escapeHtml(device.name)}" aria-pressed="${device.isOn}"></button>
                        <button type="button" class="icon-btn danger" data-action="delete" title="Remove device" aria-label="Remove ${escapeHtml(device.name)}">
                            <svg viewBox="0 0 20 20" fill="none">
                                <path d="M4.5 6h11M8 6V4.5a1 1 0 011-1h2a1 1 0 011 1V6m-5.5 0l.6 9.5a1 1 0 001 .9h3.8a1 1 0 001-.9L13.5 6" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/>
                            </svg>
                        </button>
                    </div>
                </div>

                <div class="visual-stage">
                    <div class="visual-svg-wrap">${renderDeviceVisual(device)}</div>
                    <div class="visual-metric">
                        <span class="metric-number">${device.settingValue}${escapeHtml(device.settingUnit)}</span>
                        <span class="metric-label">${escapeHtml(device.settingName)}</span>
                    </div>
                </div>

                <div class="card-slider-area">
                    <input type="range"
                           class="range-slider"
                           data-action="slider"
                           min="${device.minSetting}"
                           max="${device.maxSetting}"
                           value="${device.settingValue}"
                           style="--pct:${pct.toFixed(1)}%"
                           aria-label="${escapeHtml(device.name)} ${escapeHtml(device.settingName)}" />
                    <div class="slider-bounds">
                        <span>${device.minSetting}${escapeHtml(device.settingUnit)}</span>
                        <span>${device.maxSetting}${escapeHtml(device.settingUnit)}</span>
                    </div>
                </div>
            </article>
        `;
    }

    function refreshCardInPlace(device) {
        const card = devicesGrid.querySelector(`.device-card[data-name="${CSS.escape(device.name)}"]`);
        if (!card) return;

        const theme = getDeviceTheme(device);
        const pct = ((device.settingValue - device.minSetting) / Math.max(1, device.maxSetting - device.minSetting)) * 100;

        card.classList.toggle('is-on', device.isOn);
        card.style.setProperty('--card-accent', theme.accent);
        card.style.setProperty('--card-glow', theme.glow);

        const badgeSpan = card.querySelector('.card-type-badge span:last-child');
        if (badgeSpan) badgeSpan.textContent = `${device.deviceType} · ${device.isOn ? 'ON' : 'OFF'}`;

        const powerBtn = card.querySelector('.power-switch');
        if (powerBtn) powerBtn.setAttribute('aria-pressed', String(device.isOn));

        const metricNum = card.querySelector('.metric-number');
        if (metricNum) metricNum.textContent = `${device.settingValue}${device.settingUnit}`;

        updateDeviceVisualInPlace(card, device);

        const slider = card.querySelector('.range-slider');
        if (slider) {
            slider.value = String(device.settingValue);
            slider.style.setProperty('--pct', `${pct.toFixed(1)}%`);
        }
    }

    // ==================== Add Device Modal ====================
    function renderTypePicker() {
        typePickerGrid.innerHTML = state.deviceTypes.map(t => {
            const accent = (TYPE_META[t.typeName] || { accent: '#38bdf8' }).accent;
            const selected = state.selectedTypeForAdd?.typeName === t.typeName;
            return `
                <button type="button"
                        class="type-tile ${selected ? 'selected' : ''}"
                        data-type="${escapeHtml(t.typeName)}"
                        style="--tile-accent:${accent}">
                    <span class="type-tile-name">${escapeHtml(t.typeName)}</span>
                    <span class="type-tile-range">${escapeHtml(t.settingName)} (${t.minValue}-${t.maxValue}${escapeHtml(t.unit)})</span>
                </button>
            `;
        }).join('');

        syncInitialSliderToSelectedType();
    }

    function syncInitialSliderToSelectedType() {
        const type = state.selectedTypeForAdd;
        if (!type) return;

        const meta = TYPE_META[type.typeName] || { accent: '#38bdf8', defaultVal: type.minValue };
        const defaultVal = Math.min(type.maxValue, Math.max(type.minValue, meta.defaultVal));

        initialSettingLabel.textContent = `Initial ${type.settingName} (${type.minValue}-${type.maxValue}${type.unit})`;
        initialSettingSlider.min = String(type.minValue);
        initialSettingSlider.max = String(type.maxValue);
        initialSettingSlider.value = String(defaultVal);
        initialSettingSlider.style.setProperty('--card-accent', meta.accent);
        initialSettingMin.textContent = `${type.minValue}${type.unit}`;
        initialSettingMax.textContent = `${type.maxValue}${type.unit}`;
        updateInitialSliderReadout();
    }

    function updateInitialSliderReadout() {
        const type = state.selectedTypeForAdd;
        if (!type) return;
        const val = Number(initialSettingSlider.value);
        const pct = ((val - type.minValue) / Math.max(1, type.maxValue - type.minValue)) * 100;
        initialSettingSlider.style.setProperty('--pct', `${pct.toFixed(1)}%`);
        initialSettingReadout.textContent = `${val}${type.unit}`;
    }

    function openAddModal() {
        formError.classList.add('hidden');
        deviceNameInput.value = '';
        if (!state.selectedTypeForAdd && state.deviceTypes.length > 0) {
            state.selectedTypeForAdd = state.deviceTypes[0];
        }
        renderTypePicker();
        addModalBackdrop.classList.remove('hidden');
        requestAnimationFrame(() => addModalBackdrop.classList.add('open'));
        setTimeout(() => deviceNameInput.focus(), 80);
    }

    function closeAddModal() {
        addModalBackdrop.classList.remove('open');
        setTimeout(() => addModalBackdrop.classList.add('hidden'), 240);
    }

    // ==================== Interactions ====================
    function bindEvents() {
        openAddModalBtn.addEventListener('click', openAddModal);
        emptyAddBtn.addEventListener('click', openAddModal);
        closeAddModalBtn.addEventListener('click', closeAddModal);
        cancelAddModalBtn.addEventListener('click', closeAddModal);

        addModalBackdrop.addEventListener('click', (e) => {
            if (e.target === addModalBackdrop) closeAddModal();
        });

        document.addEventListener('keydown', (e) => {
            if (e.key === 'Escape' && !addModalBackdrop.classList.contains('hidden')) {
                closeAddModal();
            }
        });

        typePickerGrid.addEventListener('click', (e) => {
            const tile = e.target.closest('.type-tile');
            if (!tile) return;
            const found = state.deviceTypes.find(t => t.typeName === tile.dataset.type);
            if (!found) return;
            state.selectedTypeForAdd = found;
            renderTypePicker();
        });

        initialSettingSlider.addEventListener('input', updateInitialSliderReadout);

        addDeviceForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            formError.classList.add('hidden');

            const name = deviceNameInput.value.trim();
            if (!name) {
                showFormError('Please enter a device name.');
                deviceNameInput.focus();
                return;
            }

            if (!state.selectedTypeForAdd) {
                showFormError('Please choose a device type.');
                return;
            }

            const payload = {
                name,
                deviceType: state.selectedTypeForAdd.typeName,
                initialSetting: Number(initialSettingSlider.value)
            };

            try {
                const created = await apiRequest('/api/devices', {
                    method: 'POST',
                    body: JSON.stringify(payload)
                });
                state.devices.push(created);
                state.devices.sort((a, b) => a.name.localeCompare(b.name));
                closeAddModal();
                renderFilters();
                renderStats();
                renderDevices();
                showToast(`Added '${created.name}' (${created.deviceType})`, 'success');
            } catch (err) {
                showFormError(err.message);
            }
        });

        filterBar.addEventListener('click', (e) => {
            const chip = e.target.closest('.filter-chip');
            if (!chip) return;
            state.activeFilter = chip.dataset.filter;
            renderFilters();
            renderDevices();
        });

        allOffBtn.addEventListener('click', async () => {
            const activeDevices = state.devices.filter(d => d.isOn);
            if (activeDevices.length === 0) return;

            try {
                await Promise.all(activeDevices.map(async (dev) => {
                    const updated = await apiRequest(`/api/devices/${encodeURIComponent(dev.name)}/power`, {
                        method: 'PATCH',
                        body: JSON.stringify({ isOn: false })
                    });
                    Object.assign(dev, updated);
                    refreshCardInPlace(dev);
                }));
                renderStats();
                showToast(`Turned off ${activeDevices.length} device(s)`, 'info');
            } catch (err) {
                showToast(err.message, 'error');
            }
        });

        // Delegated card click actions (toggle / delete)
        devicesGrid.addEventListener('click', async (e) => {
            const btn = e.target.closest('[data-action]');
            if (!btn) return;

            const card = btn.closest('.device-card');
            if (!card) return;

            const name = card.dataset.name;
            const device = state.devices.find(d => d.name === name);
            if (!device) return;

            if (btn.dataset.action === 'toggle') {
                // Optimistic toggle for crisp feel
                device.isOn = !device.isOn;
                refreshCardInPlace(device);
                renderStats();

                try {
                    const updated = await apiRequest(`/api/devices/${encodeURIComponent(name)}/toggle`, {
                        method: 'POST'
                    });
                    Object.assign(device, updated);
                    refreshCardInPlace(device);
                    renderStats();
                } catch (err) {
                    device.isOn = !device.isOn;
                    refreshCardInPlace(device);
                    renderStats();
                    showToast(err.message, 'error');
                }
            } else if (btn.dataset.action === 'delete') {
                card.classList.add('removing');
                try {
                    await apiRequest(`/api/devices/${encodeURIComponent(name)}`, {
                        method: 'DELETE'
                    });
                    setTimeout(() => {
                        state.devices = state.devices.filter(d => d.name !== name);
                        renderFilters();
                        renderStats();
                        renderDevices();
                    }, 240);
                    showToast(`Removed '${name}'`, 'info');
                } catch (err) {
                    card.classList.remove('removing');
                    showToast(err.message, 'error');
                }
            }
        });

        // Smooth live slider dragging with debounced API persistence
        devicesGrid.addEventListener('input', (e) => {
            const slider = e.target.closest('[data-action="slider"]');
            if (!slider) return;

            const card = slider.closest('.device-card');
            if (!card) return;

            const name = card.dataset.name;
            const device = state.devices.find(d => d.name === name);
            if (!device) return;

            const newVal = Number(slider.value);
            device.settingValue = newVal;
            refreshCardInPlace(device);

            if (state.sliderTimers.has(name)) {
                clearTimeout(state.sliderTimers.get(name));
            }

            const timer = setTimeout(async () => {
                state.sliderTimers.delete(name);
                try {
                    const updated = await apiRequest(`/api/devices/${encodeURIComponent(name)}/setting`, {
                        method: 'PATCH',
                        body: JSON.stringify({ value: newVal })
                    });
                    Object.assign(device, updated);
                    refreshCardInPlace(device);
                } catch (err) {
                    showToast(err.message, 'error');
                }
            }, 180);

            state.sliderTimers.set(name, timer);
        });
    }

    function showFormError(msg) {
        formError.textContent = msg;
        formError.classList.remove('hidden');
    }

    function showToast(message, type = 'info') {
        const toast = document.createElement('div');
        toast.className = `toast toast-${type}`;
        toast.textContent = message;
        toastContainer.appendChild(toast);

        setTimeout(() => {
            toast.classList.add('leaving');
            setTimeout(() => toast.remove(), 260);
        }, 2800);
    }

    function escapeHtml(str) {
        return String(str)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    init();
})();
