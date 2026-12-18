(() => {
    const state = {
        rooms: [],
        deviceTypes: [],
        devices: [],
        scenes: [],
        energy: null,
        activity: [],
        automations: [],
        themeState: null,
        wattHistory: [],
        activeRoomId: 'ALL',
        activeTypeFilter: 'ALL',
        searchQuery: '',
        selectedTypeForAdd: null,
        selectedNewTypeIcon: 'droplet',
        selectedNewTypeColor: '#D95338',
        sliderTimers: new Map(),
        eventSource: null,
        syncRefreshTimer: null,
        inFlightLoad: null,
        aiAbortController: null,
        tiltRafId: null
    };

    const CURATED_SWATCHES = [
        { hex: '#D95338', name: 'Terracotta' },
        { hex: '#237A65', name: 'Eucalyptus' },
        { hex: '#2563A6', name: 'Nordic Blue' },
        { hex: '#D9821E', name: 'Honey Amber' },
        { hex: '#7A4988', name: 'Plum' },
        { hex: '#6B7D3B', name: 'Olive' },
        { hex: '#B85A6B', name: 'Rose Clay' }
    ];

    const ICON_PATHS = {
        sliders: '<path d="M4 6h16M4 12h16M4 18h16" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/><circle cx="8" cy="6" r="2" fill="currentColor"/><circle cx="15" cy="12" r="2" fill="currentColor"/><circle cx="10" cy="18" r="2" fill="currentColor"/>',
        droplet: '<path d="M12 3.5C12 3.5 6 10.2 6 14.2a6 6 0 0012 0C18 10.2 12 3.5 12 3.5Z" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/>',
        thermometer: '<path d="M10 13.5V5a2 2 0 114 0v8.5a4 4 0 11-4 0Z" stroke="currentColor" stroke-width="1.8"/><circle cx="12" cy="16" r="1.6" fill="currentColor"/>',
        zap: '<path d="M13 3L5.5 13H12l-1 8 7.5-10H12l1-8Z" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/>',
        flame: '<path d="M12 3.5c2 3 5 5.4 5 9.5a5 5 0 01-10 0c0-2 1-4 2.5-5.5.2 1.8 1.2 2.5 2.5 2.5 0-2.5-.5-4.5 0-6.5Z" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/>',
        speaker: '<rect x="6" y="3.5" width="12" height="17" rx="2.5" stroke="currentColor" stroke-width="1.8"/><circle cx="12" cy="8" r="1.4" fill="currentColor"/><circle cx="12" cy="14.5" r="3" stroke="currentColor" stroke-width="1.8"/>',
        lock: '<rect x="5" y="10.5" width="14" height="9.5" rx="2.5" stroke="currentColor" stroke-width="1.8"/><path d="M8 10.5V7.5a4 4 0 018 0v3" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/>',
        sun: '<circle cx="12" cy="12" r="4" stroke="currentColor" stroke-width="1.8"/><path d="M12 3v2M12 19v2M3 12h2M19 12h2M5.6 5.6l1.4 1.4M17 17l1.4 1.4M18.4 5.6L17 7M7 17l-1.4 1.4" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/>',
        wind: '<path d="M4 9h11a2.5 2.5 0 10-2.5-2.5M4 13h14a2.5 2.5 0 11-2.5 2.5M4 17h7" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/>',
        fan: '<circle cx="12" cy="12" r="2.2" fill="currentColor"/><path d="M12 10C10 5 14 3 15.5 6.5M14 12c5-2 7 2 3.5 3.5M12 14c2 5-2 7-3.5 3.5M10 12c-5 2-7-2-3.5-3.5" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/>',
        tv: '<rect x="3.5" y="5" width="17" height="11" rx="2" stroke="currentColor" stroke-width="1.8"/><path d="M8 19h8M12 16v3" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/>',
        moon: '<path d="M18.5 14A7.5 7.5 0 0110 5.5a7.5 7.5 0 108.5 8.5Z" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round"/>',
        sparkles: '<path d="M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8L12 3Z" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"/>'
    };

    const $ = (id) => document.getElementById(id);

    // Core UI
    const devicesGrid = $('devicesGrid');
    const emptyState = $('emptyState');
    const roomBar = $('roomBar');
    const roomQuickActions = $('roomQuickActions');
    const roomOnBtn = $('roomOnBtn');
    const roomOffBtn = $('roomOffBtn');
    const filterBar = $('filterBar');
    const scenesRow = $('scenesRow');
    const searchInput = $('searchInput');

    // Stats & Energy
    const statTotal = $('statTotal');
    const statActive = $('statActive');
    const statRooms = $('statRooms');
    const statClock = $('statClock');
    const statActivePct = $('statActivePct');
    const activityRingFill = $('activityRingFill');
    const heroHeadline = $('heroHeadline');
    const heroSubline = $('heroSubline');
    const energyWatts = $('energyWatts');
    const energyCost = $('energyCost');
    const energyDaily = $('energyDaily');
    const sparkLine = $('sparkLine');
    const sparkArea = $('sparkArea');
    const apiStatusDot = $('apiStatusDot');
    const apiStatusText = $('apiStatusText');
    const allOffBtn = $('allOffBtn');
    const themeToggleBtn = $('themeToggleBtn');
    const automationCountBadge = $('automationCountBadge');

    // Drawer
    const drawerBackdrop = $('drawerBackdrop');
    const openDrawerBtn = $('openDrawerBtn');
    const closeDrawerBtn = $('closeDrawerBtn');
    const drawerTabActivity = $('drawerTabActivity');
    const drawerTabAutomations = $('drawerTabAutomations');
    const activityList = $('activityList');
    const clearActivityBtn = $('clearActivityBtn');
    const automationForm = $('automationForm');
    const autoNameInput = $('autoNameInput');
    const autoTriggerSelect = $('autoTriggerSelect');
    const autoDelayGroup = $('autoDelayGroup');
    const autoTimeGroup = $('autoTimeGroup');
    const autoDelayInput = $('autoDelayInput');
    const autoTimeInput = $('autoTimeInput');
    const autoActionSelect = $('autoActionSelect');
    const autoTargetGroup = $('autoTargetGroup');
    const autoTargetSelect = $('autoTargetSelect');
    const autoFormError = $('autoFormError');
    const automationsList = $('automationsList');

    // Add Device Modal
    const addModalBackdrop = $('addModalBackdrop');
    const openAddModalBtn = $('openAddModalBtn');
    const emptyAddBtn = $('emptyAddBtn');
    const closeAddModalBtn = $('closeAddModalBtn');
    const cancelAddModalBtn = $('cancelAddModalBtn');
    const inlineNewTypeBtn = $('inlineNewTypeBtn');
    const addDeviceForm = $('addDeviceForm');
    const deviceNameInput = $('deviceNameInput');
    const deviceRoomSelect = $('deviceRoomSelect');
    const typePickerGrid = $('typePickerGrid');
    const initialSettingLabel = $('initialSettingLabel');
    const initialSettingSlider = $('initialSettingSlider');
    const initialSettingReadout = $('initialSettingReadout');
    const initialSettingMin = $('initialSettingMin');
    const initialSettingMax = $('initialSettingMax');
    const formError = $('formError');

    // Add Type Modal
    const addTypeModalBackdrop = $('addTypeModalBackdrop');
    const openAddTypeModalBtn = $('openAddTypeModalBtn');
    const emptyAddTypeBtn = $('emptyAddTypeBtn');
    const closeAddTypeModalBtn = $('closeAddTypeModalBtn');
    const cancelAddTypeModalBtn = $('cancelAddTypeModalBtn');
    const addTypeForm = $('addTypeForm');
    const newTypeNameInput = $('newTypeNameInput');
    const newSettingNameInput = $('newSettingNameInput');
    const newMinInput = $('newMinInput');
    const newMaxInput = $('newMaxInput');
    const newUnitInput = $('newUnitInput');
    const newWattsInput = $('newWattsInput');
    const iconPickerRow = $('iconPickerRow');
    const colorSwatchRow = $('colorSwatchRow');
    const typePreviewBanner = $('typePreviewBanner');
    const previewIconWrap = $('previewIconWrap');
    const previewTypeName = $('previewTypeName');
    const previewTypeRange = $('previewTypeRange');
    const typeFormError = $('typeFormError');

    // Save Scene Modal
    const sceneModalBackdrop = $('sceneModalBackdrop');
    const openSaveSceneBtn = $('openSaveSceneBtn');
    const closeSceneModalBtn = $('closeSceneModalBtn');
    const cancelSceneModalBtn = $('cancelSceneModalBtn');
    const saveSceneForm = $('saveSceneForm');
    const sceneNameInput = $('sceneNameInput');
    const sceneDescInput = $('sceneDescInput');
    const sceneFormError = $('sceneFormError');

    // Add Room Modal
    const roomModalBackdrop = $('roomModalBackdrop');
    const closeRoomModalBtn = $('closeRoomModalBtn');
    const cancelRoomModalBtn = $('cancelRoomModalBtn');
    const addRoomForm = $('addRoomForm');
    const roomNameInput = $('roomNameInput');
    const roomFormError = $('roomFormError');

    // AI Studio Drawer
    const aiStudioBackdrop = $('aiStudioBackdrop');
    const openAiStudioBtn = $('openAiStudioBtn');
    const closeAiStudioBtn = $('closeAiStudioBtn');
    const aiThemeForm = $('aiThemeForm');
    const aiProviderSelect = $('aiProviderSelect');
    const aiKeyGroup = $('aiKeyGroup');
    const aiApiKeyInput = $('aiApiKeyInput');
    const aiPromptInput = $('aiPromptInput');
    const quickVibeChips = $('quickVibeChips');
    const aiThemeError = $('aiThemeError');
    const aiApplyBtn = $('aiApplyBtn');
    const aiResetBtn = $('aiResetBtn');
    const aiHistoryCount = $('aiHistoryCount');
    const aiHistoryList = $('aiHistoryList');

    // Mobile Modal
    const mobileModalBackdrop = $('mobileModalBackdrop');
    const openMobileModalBtn = $('openMobileModalBtn');
    const closeMobileModalBtn = $('closeMobileModalBtn');
    const cancelMobileModalBtn = $('cancelMobileModalBtn');
    const lanMobileUrl = $('lanMobileUrl');
    const copyMobileUrlBtn = $('copyMobileUrlBtn');

    const toastContainer = $('toastContainer');

    // ==================== API Helper ====================
    async function apiRequest(url, options = {}) {
        const res = await fetch(url, {
            headers: { 'Content-Type': 'application/json', ...(options.headers || {}) },
            ...options
        });
        if (res.status === 204) return null;
        const data = await res.json().catch(() => null);
        if (!res.ok) throw new Error(data?.error || `Request failed (${res.status})`);
        return data;
    }

    // ==================== Init & Real-Time SSE ====================
    async function init() {
        restoreTheme();
        startClock();
        renderIconAndColorPickers();
        bindEvents();
        await loadAllState();
        connectRealtimeStream();
    }

    async function loadAllState(inPlaceDevicesOnly = false) {
        if (state.inFlightLoad) {
            return state.inFlightLoad;
        }

        state.inFlightLoad = (async () => {
            try {
                const boot = await apiRequest('/api/bootstrap');
                const { rooms, deviceTypes: types, devices, scenes, energy, activity, automations, theme: themeState } = boot;

                const deviceCountChanged = devices.length !== state.devices.length;
                state.rooms = rooms;
                state.deviceTypes = types;
                state.devices = devices;
                state.scenes = scenes;
                state.energy = energy;
                state.activity = activity;
                state.automations = automations;
                state.themeState = themeState;

                if (window.AtelierTheme) {
                    window.AtelierTheme.apply(themeState.activeTheme, themeState.isDefault);
                }
                renderThemeHistory();

                if (!state.selectedTypeForAdd || !types.some(t => t.typeName === state.selectedTypeForAdd.typeName)) {
                    state.selectedTypeForAdd = types[0] || null;
                }

                pushWattSample(energy.totalLiveWatts);
                renderStats();
                renderEnergy();
                renderScenes();
                renderRooms();
                renderTypeFilters();
                renderActivity();
                renderAutomations();
                syncAutomationTargetOptions();

                if (inPlaceDevicesOnly && !deviceCountChanged && state.searchQuery === '') {
                    state.devices.forEach(d => refreshCardInPlace(d));
                } else {
                    renderDevices();
                }
            } catch (err) {
                setOnlineStatus(false, 'API Disconnected');
                showToast(`Could not load SmartHome data: ${err.message}`, 'error');
            } finally {
                state.inFlightLoad = null;
            }
        })();

        return state.inFlightLoad;
    }

    function connectRealtimeStream() {
        if (state.eventSource) state.eventSource.close();
        const es = new EventSource('/api/events');
        state.eventSource = es;

        es.addEventListener('connected', () => {
            setOnlineStatus(true, 'Live Sync · SQLite + SignalR');
        });

        es.addEventListener('state', (ev) => {
            const msg = JSON.parse(ev.data || '{}');
            clearTimeout(state.syncRefreshTimer);
            state.syncRefreshTimer = setTimeout(() => {
                const softReasons = new Set(['device_toggled', 'device_power', 'device_setting', 'scene_executed', 'room_power', 'all_power', 'theme_changed']);
                loadAllState(softReasons.has(msg.reason));
                if (msg.reason === 'automation_triggered') {
                    showToast('Scheduled automation triggered!', 'info');
                }
            }, 90);
        });

        es.onerror = () => {
            setOnlineStatus(false, 'Reconnecting live sync…');
        };
    }

    function setOnlineStatus(online, label) {
        apiStatusDot.classList.toggle('offline', !online);
        apiStatusText.textContent = label;
    }

    function restoreTheme() {
        document.documentElement.setAttribute('data-theme', localStorage.getItem('atelier-theme') || 'day');
    }

    function toggleTheme() {
        if (document.documentElement.dataset.aiActive === '1') {
            showToast('Custom AI theme active — use AI Studio to change or reset.', 'info');
            openModal(aiStudioBackdrop, aiPromptInput);
            return;
        }
        const next = (document.documentElement.getAttribute('data-theme') || 'day') === 'day' ? 'evening' : 'day';
        document.documentElement.setAttribute('data-theme', next);
        localStorage.setItem('atelier-theme', next);
        showToast(next === 'evening' ? 'Cozy Evening ambiance' : 'Warm Day ambiance', 'info');
    }

    function renderThemeHistory() {
        const history = state.themeState?.history || [];
        aiHistoryCount.textContent = `${history.length} / 5`;

        if (history.length === 0) {
            aiHistoryList.innerHTML = '<p style="font-size:0.82rem;color:var(--ink-secondary);text-align:center;padding:18px 0;">No custom AI themes yet. Try a prompt above!</p>';
            return;
        }

        aiHistoryList.innerHTML = history.map(item => {
            const c = item.config || {};
            const dt = new Date(item.createdAtUtc).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
            return `
                <div class="history-card ${item.isActive ? 'active' : ''}">
                    <div class="history-top">
                        <strong>${escapeHtml(item.themeName)}</strong>
                        <div class="history-swatches">
                            <span class="history-swatch" style="background:${escapeHtml(c.bgCanvas || '#fff')}" title="Canvas"></span>
                            <span class="history-swatch" style="background:${escapeHtml(c.bgCard || '#fff')}" title="Card"></span>
                            <span class="history-swatch" style="background:${escapeHtml(c.brandPrimary || '#d95338')}" title="Primary"></span>
                            <span class="history-swatch" style="background:${escapeHtml(c.brandSage || '#237a65')}" title="Secondary"></span>
                        </div>
                    </div>
                    <p class="history-prompt">"${escapeHtml(item.prompt)}"</p>
                    <div class="history-foot">
                        <span>${escapeHtml(item.provider)} · ${dt}</span>
                        ${item.isActive
                            ? '<span class="mini-pill mini-pill-sage" style="cursor:default;">Active</span>'
                            : `<button type="button" class="mini-pill" data-restore-theme="${item.id}">Restore</button>`}
                    </div>
                </div>`;
        }).join('');
    }

    function startClock() {
        const tick = () => {
            statClock.textContent = new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
        };
        tick();
        setInterval(tick, 10000);
    }

    // ==================== Accent & Visuals ====================
    function getTypeMeta(typeName) {
        return state.deviceTypes.find(t => t.typeName.toLowerCase() === String(typeName).toLowerCase());
    }

    function getDeviceAccent(device) {
        if (device.deviceType === 'AC') {
            const t = (device.settingValue - device.minSetting) / Math.max(1, device.maxSetting - device.minSetting);
            if (t < 0.4) return '#2563A6';
            if (t < 0.72) return '#237A65';
            return '#D95338';
        }
        return getTypeMeta(device.deviceType)?.accentColor || '#D95338';
    }

    function renderDeviceVisual(device) {
        const pct = (device.settingValue - device.minSetting) / Math.max(1, device.maxSetting - device.minSetting);
        const accent = getDeviceAccent(device);
        const muted = '#9A9086';

        switch (device.deviceType) {
            case 'AC': {
                const fanSpeed = (0.65 + (1 - pct) * 1.9).toFixed(2);
                return `
                    <svg viewBox="0 0 92 92" fill="none" class="svg-ac" style="--fan-speed:${fanSpeed}s">
                        <circle class="ac-ring" cx="46" cy="46" r="36" stroke="${device.isOn ? accent : muted}" stroke-width="1.8" opacity="${device.isOn ? 0.5 : 0.25}" stroke-dasharray="5 5"/>
                        <circle class="ac-inner-ring" cx="46" cy="46" r="28" fill="none" stroke="${device.isOn ? accent : muted}" stroke-width="1.8" opacity="${device.isOn ? 0.85 : 0.4}"/>
                        <g class="ac-blades" fill="${device.isOn ? accent : muted}">
                            <path d="M46 46 C42 26, 52 18, 56 26 C59 32, 52 41, 46 46Z" opacity="0.92"/>
                            <path d="M46 46 C66 42, 74 52, 66 56 C60 59, 51 52, 46 46Z" opacity="0.92"/>
                            <path d="M46 46 C50 66, 40 74, 36 66 C33 60, 40 51, 46 46Z" opacity="0.92"/>
                            <path d="M46 46 C26 50, 18 40, 26 36 C32 33, 41 40, 46 46Z" opacity="0.92"/>
                        </g>
                        <circle class="ac-hub" cx="46" cy="46" r="6.5" fill="var(--bg-card)" stroke="${device.isOn ? accent : muted}" stroke-width="2.2"/>
                        <g stroke="${accent}" stroke-width="1.8" stroke-linecap="round">
                            <path class="ac-wave" d="M24 20 Q28 15 32 20"/>
                            <path class="ac-wave" d="M42 14 Q46 9 50 14"/>
                            <path class="ac-wave" d="M60 20 Q64 15 68 20"/>
                        </g>
                    </svg>`;
            }
            case 'TV': {
                const mults = [0.5, 0.95, 0.72, 1.0, 0.62];
                const bars = mults.map((mult, idx) => {
                    const scale = device.isOn ? Math.max(0.14, pct * mult).toFixed(2) : '0.12';
                    return `<rect class="tv-bar" data-mult="${mult}" x="${25 + idx * 9.5}" y="27" width="5.5" height="24" rx="2.75" fill="${device.isOn ? accent : muted}" style="--eq-scale:${scale}; transform: scaleY(${scale});"/>`;
                }).join('');
                return `
                    <svg viewBox="0 0 92 92" fill="none" class="svg-tv">
                        <rect class="tv-bezel" x="12" y="16" width="68" height="46" rx="9" fill="var(--bg-card)" stroke="${device.isOn ? accent : muted}" stroke-width="2.2"/>
                        <rect class="tv-screen-glow" x="17" y="21" width="58" height="36" rx="5" fill="${accent}" fill-opacity="0.14"/>
                        <g>${bars}</g>
                        <path class="tv-stand" d="M34 71h24M46 62v9" stroke="${device.isOn ? accent : muted}" stroke-width="2.5" stroke-linecap="round"/>
                    </svg>`;
            }
            case 'BalconyDoor': {
                const shift = (pct * 20).toFixed(1);
                const clipId = `doorClip-${cssSafeId(device.name)}`;
                return `
                    <svg viewBox="0 0 92 92" fill="none" class="svg-door">
                        <defs><clipPath id="${clipId}"><rect x="15" y="13" width="62" height="66" rx="6"/></clipPath></defs>
                        <g class="balcony-sky" clip-path="url(#${clipId})" opacity="${(0.35 + pct * 0.65).toFixed(2)}">
                            <rect class="balcony-sky-bg" x="15" y="13" width="62" height="66" fill="${device.isOn ? accent : muted}" fill-opacity="${device.isOn ? '0.16' : '0.08'}"/>
                            <circle class="balcony-sun" cx="46" cy="31" r="6.5" fill="${device.isOn ? '#E07A3F' : muted}" opacity="0.82"/>
                            <path class="balcony-cloud" d="M27 39h14a3 3 0 000-6 4 4 0 00-7.5-1A3 3 0 0027 39Z" fill="var(--bg-card)" opacity="0.85"/>
                            <path d="M15 61h62M26 61v18M39 61v18M53 61v18M66 61v18" stroke="${muted}" stroke-width="1.4" opacity="0.5"/>
                        </g>
                        <g clip-path="url(#${clipId})">
                            <g class="door-panel-left" style="transform: translateX(-${shift}px)">
                                <rect class="door-stroke" x="15" y="13" width="31" height="66" fill="var(--bg-card)" fill-opacity="0.92" stroke="${device.isOn ? accent : muted}" stroke-width="1.9"/>
                                <line class="door-handle" x1="40" y1="41" x2="40" y2="52" stroke="${device.isOn ? accent : muted}" stroke-width="2.2" stroke-linecap="round"/>
                            </g>
                            <g class="door-panel-right" style="transform: translateX(${shift}px)">
                                <rect class="door-stroke" x="46" y="13" width="31" height="66" fill="var(--bg-card)" fill-opacity="0.92" stroke="${device.isOn ? accent : muted}" stroke-width="1.9"/>
                                <line class="door-handle" x1="52" y1="41" x2="52" y2="52" stroke="${device.isOn ? accent : muted}" stroke-width="2.2" stroke-linecap="round"/>
                            </g>
                        </g>
                        <rect class="door-frame" x="15" y="13" width="62" height="66" rx="6" stroke="${device.isOn ? accent : muted}" stroke-width="2.2"/>
                    </svg>`;
            }
            case 'SmartLight': {
                const glowOpacity = device.isOn ? (0.18 + pct * 0.82).toFixed(2) : '0';
                const lightScale = (0.76 + pct * 0.34).toFixed(2);
                return `
                    <svg viewBox="0 0 92 92" fill="none" class="svg-light">
                        <circle class="light-cone" cx="46" cy="40" r="30" fill="${accent}" fill-opacity="0.22" opacity="${glowOpacity}" style="--light-scale:${lightScale}; transform:scale(${lightScale});"/>
                        <g class="light-rays" stroke="${accent}" stroke-width="2.2" stroke-linecap="round" opacity="${glowOpacity}">
                            <line x1="46" y1="7" x2="46" y2="14"/><line x1="20" y1="18" x2="25" y2="23"/><line x1="72" y1="18" x2="67" y2="23"/><line x1="13" y1="40" x2="20" y2="40"/><line x1="79" y1="40" x2="72" y2="40"/>
                        </g>
                        <path class="light-bulb" d="M32 40a14 14 0 1128 0c0 5.5-3.2 9.2-5.5 13H37.5c-2.3-3.8-5.5-7.5-5.5-13Z"
                              fill="${device.isOn ? accent : 'var(--bg-card)'}" fill-opacity="${device.isOn ? (0.28 + pct * 0.65).toFixed(2) : '1'}" stroke="${device.isOn ? accent : muted}" stroke-width="2.2"/>
                        <rect x="38" y="56" width="16" height="5.5" rx="2.2" fill="${muted}" opacity="0.65"/>
                        <rect x="40" y="64" width="12" height="4.5" rx="2.2" fill="${muted}" opacity="0.45"/>
                    </svg>`;
            }
            case 'SmartWindow': {
                const tiltDeg = -(pct * 42).toFixed(1);
                const breezy = device.isOn && device.settingValue > 0;
                return `
                    <svg viewBox="0 0 92 92" fill="none" class="svg-window">
                        <rect class="window-frame" x="19" y="15" width="54" height="58" rx="5" stroke="${device.isOn ? accent : muted}" stroke-width="2.2" fill="var(--bg-card)" fill-opacity="0.45"/>
                        <g class="window-sash" style="transform: perspective(150px) rotateX(${tiltDeg}deg)">
                            <rect class="window-pane" x="23" y="19" width="46" height="50" rx="3" fill="${device.isOn ? accent : 'var(--bg-card)'}" fill-opacity="${device.isOn ? '0.16' : '0.85'}" stroke="${device.isOn ? accent : muted}" stroke-width="1.8"/>
                            <line class="window-mullion" x1="46" y1="19" x2="46" y2="69" stroke="${device.isOn ? accent : muted}" stroke-width="1.4" opacity="0.65"/>
                            <line class="window-mullion" x1="23" y1="44" x2="69" y2="44" stroke="${device.isOn ? accent : muted}" stroke-width="1.4" opacity="0.65"/>
                        </g>
                        <path class="breeze-ribbon ${breezy ? 'active' : ''}" d="M8 31 Q28 24 46 31" stroke="${accent}" stroke-width="2.2" stroke-linecap="round"/>
                        <path class="breeze-ribbon ${breezy ? 'active' : ''}" d="M12 44 Q32 37 52 44" stroke="${accent}" stroke-width="2.2" stroke-linecap="round"/>
                    </svg>`;
            }
            default: {
                const radius = 34;
                const c = 2 * Math.PI * radius;
                const iconKey = getTypeMeta(device.deviceType)?.icon || 'sliders';
                return `
                    <svg viewBox="0 0 92 92" fill="none" class="svg-custom">
                        <circle cx="46" cy="46" r="${radius}" stroke="var(--track-bg)" stroke-width="5.5"/>
                        <circle class="custom-arc-fill" cx="46" cy="46" r="${radius}" stroke="${device.isOn ? accent : muted}" stroke-width="5.5" stroke-linecap="round" stroke-dasharray="${c.toFixed(2)}" stroke-dashoffset="${(c * (1 - pct)).toFixed(2)}" transform="rotate(-90 46 46)"/>
                        <g class="custom-icon-center" transform="translate(31, 31) scale(1.25)" style="color:${device.isOn ? accent : muted}">${ICON_PATHS[iconKey] || ICON_PATHS.sliders}</g>
                    </svg>`;
            }
        }
    }

    function updateDeviceVisualInPlace(card, device) {
        const pct = (device.settingValue - device.minSetting) / Math.max(1, device.maxSetting - device.minSetting);
        const accent = getDeviceAccent(device);
        const muted = '#9A9086';

        switch (device.deviceType) {
            case 'AC':
                card.querySelector('.svg-ac')?.style.setProperty('--fan-speed', `${(0.65 + (1 - pct) * 1.9).toFixed(2)}s`);
                card.querySelector('.ac-ring')?.setAttribute('stroke', device.isOn ? accent : muted);
                card.querySelector('.ac-ring')?.setAttribute('opacity', device.isOn ? '0.5' : '0.25');
                card.querySelector('.ac-inner-ring')?.setAttribute('stroke', device.isOn ? accent : muted);
                card.querySelector('.ac-blades')?.setAttribute('fill', device.isOn ? accent : muted);
                card.querySelector('.ac-hub')?.setAttribute('stroke', device.isOn ? accent : muted);
                card.querySelectorAll('.ac-wave').forEach(w => w.parentElement?.setAttribute('stroke', accent));
                break;
            case 'TV':
                card.querySelector('.tv-bezel')?.setAttribute('stroke', device.isOn ? accent : muted);
                card.querySelector('.tv-stand')?.setAttribute('stroke', device.isOn ? accent : muted);
                card.querySelectorAll('.tv-bar').forEach(bar => {
                    const scale = device.isOn ? Math.max(0.14, pct * Number(bar.dataset.mult || 1)).toFixed(2) : '0.12';
                    bar.setAttribute('fill', device.isOn ? accent : muted);
                    bar.style.setProperty('--eq-scale', scale);
                    bar.style.transform = `scaleY(${scale})`;
                });
                break;
            case 'BalconyDoor': {
                const shift = (pct * 20).toFixed(1);
                const l = card.querySelector('.door-panel-left');
                const r = card.querySelector('.door-panel-right');
                if (l) l.style.transform = `translateX(-${shift}px)`;
                if (r) r.style.transform = `translateX(${shift}px)`;
                card.querySelector('.balcony-sky')?.setAttribute('opacity', (0.35 + pct * 0.65).toFixed(2));
                card.querySelector('.balcony-sky-bg')?.setAttribute('fill', device.isOn ? accent : muted);
                card.querySelector('.balcony-sky-bg')?.setAttribute('fill-opacity', device.isOn ? '0.16' : '0.08');
                card.querySelector('.balcony-sun')?.setAttribute('fill', device.isOn ? '#E07A3F' : muted);
                card.querySelectorAll('.door-stroke,.door-handle').forEach(el => el.setAttribute('stroke', device.isOn ? accent : muted));
                card.querySelector('.door-frame')?.setAttribute('stroke', device.isOn ? accent : muted);
                break;
            }
            case 'SmartLight': {
                const glow = device.isOn ? (0.18 + pct * 0.82).toFixed(2) : '0';
                const sc = (0.76 + pct * 0.34).toFixed(2);
                const cone = card.querySelector('.light-cone');
                if (cone) {
                    cone.setAttribute('opacity', glow);
                    cone.style.setProperty('--light-scale', sc);
                    cone.style.transform = `scale(${sc})`;
                }
                card.querySelector('.light-rays')?.setAttribute('opacity', glow);
                const bulb = card.querySelector('.light-bulb');
                if (bulb) {
                    bulb.setAttribute('fill', device.isOn ? accent : 'var(--bg-card)');
                    bulb.setAttribute('fill-opacity', device.isOn ? (0.28 + pct * 0.65).toFixed(2) : '1');
                    bulb.setAttribute('stroke', device.isOn ? accent : muted);
                }
                break;
            }
            case 'SmartWindow': {
                const sash = card.querySelector('.window-sash');
                if (sash) sash.style.transform = `perspective(150px) rotateX(${-(pct * 42).toFixed(1)}deg)`;
                card.querySelector('.window-frame')?.setAttribute('stroke', device.isOn ? accent : muted);
                const pane = card.querySelector('.window-pane');
                if (pane) {
                    pane.setAttribute('fill', device.isOn ? accent : 'var(--bg-card)');
                    pane.setAttribute('fill-opacity', device.isOn ? '0.16' : '0.85');
                    pane.setAttribute('stroke', device.isOn ? accent : muted);
                }
                card.querySelectorAll('.window-mullion').forEach(el => el.setAttribute('stroke', device.isOn ? accent : muted));
                card.querySelectorAll('.breeze-ribbon').forEach(el => el.classList.toggle('active', device.isOn && device.settingValue > 0));
                break;
            }
            default: {
                const c = 2 * Math.PI * 34;
                const arc = card.querySelector('.custom-arc-fill');
                if (arc) {
                    arc.setAttribute('stroke-dashoffset', (c * (1 - pct)).toFixed(2));
                    arc.setAttribute('stroke', device.isOn ? accent : muted);
                }
                const iconG = card.querySelector('.custom-icon-center');
                if (iconG) iconG.style.color = device.isOn ? accent : muted;
                break;
            }
        }
    }

    function cssSafeId(str) { return str.replace(/[^a-zA-Z0-9_-]/g, '_'); }

    // ==================== Renderers ====================
    function renderStats() {
        const total = state.devices.length;
        const active = state.devices.filter(d => d.isOn).length;
        const pct = total === 0 ? 0 : Math.round((active / total) * 100);

        statTotal.textContent = total;
        statActive.textContent = active;
        statRooms.textContent = state.rooms.length;
        statActivePct.textContent = `${pct}%`;

        const c = 2 * Math.PI * 36;
        activityRingFill.style.strokeDashoffset = (c * (1 - pct / 100)).toFixed(2);

        if (total === 0) {
            heroHeadline.textContent = 'Ready to Connect';
            heroSubline.textContent = 'Add a device or create a custom type.';
        } else if (active === 0) {
            heroHeadline.textContent = 'Calm & Standby';
            heroSubline.textContent = `All ${total} device(s) resting quietly.`;
        } else if (active === total) {
            heroHeadline.textContent = 'Full House Active';
            heroSubline.textContent = `All ${active} devices are running.`;
        } else {
            heroHeadline.textContent = 'Comfortably Active';
            heroSubline.textContent = `${active} of ${total} devices running now.`;
        }

        allOffBtn.disabled = active === 0;
        automationCountBadge.textContent = state.automations.filter(a => a.isEnabled).length;
    }

    function pushWattSample(watts) {
        if (state.wattHistory.length === 0) {
            for (let i = 0; i < 12; i++) state.wattHistory.push(watts);
        } else {
            state.wattHistory.push(watts);
            if (state.wattHistory.length > 18) state.wattHistory.shift();
        }
    }

    function renderEnergy() {
        const e = state.energy || { totalLiveWatts: 0, estimatedHourlyCostUsd: 0, estimatedDailyKwh: 0 };
        energyWatts.textContent = e.totalLiveWatts >= 1000
            ? `${(e.totalLiveWatts / 1000).toFixed(2)} kW`
            : `${e.totalLiveWatts} W`;
        energyCost.textContent = `$${e.estimatedHourlyCostUsd.toFixed(2)}/hr`;
        energyDaily.textContent = `${e.estimatedDailyKwh.toFixed(1)} kWh/day`;

        const samples = state.wattHistory;
        if (samples.length < 2) return;

        const maxVal = Math.max(100, ...samples) * 1.15;
        const w = 240;
        const h = 42;
        const step = w / (samples.length - 1);

        const pts = samples.map((v, i) => [
            (i * step).toFixed(1),
            (h - 4 - (v / maxVal) * (h - 10)).toFixed(1)
        ]);

        const lineD = pts.map((p, i) => `${i === 0 ? 'M' : 'L'}${p[0]} ${p[1]}`).join(' ');
        const areaD = `${lineD} L${w} ${h} L0 ${h} Z`;
        sparkLine.setAttribute('d', lineD);
        sparkArea.setAttribute('d', areaD);
    }

    function renderScenes() {
        scenesRow.innerHTML = state.scenes.map(s => `
            <div class="scene-card" data-scene-id="${s.id}" style="--scene-accent:${escapeHtml(s.accentColor)}" role="button" tabindex="0">
                <div class="scene-icon">
                    <svg viewBox="0 0 24 24" fill="none">${ICON_PATHS[s.icon] || ICON_PATHS.sparkles}</svg>
                </div>
                <div class="scene-meta">
                    <strong>${escapeHtml(s.name)}</strong>
                    <span title="${escapeHtml(s.description)}">${escapeHtml(s.description)}</span>
                </div>
                ${!s.isBuiltIn ? `<button type="button" class="scene-delete" data-delete-scene="${s.id}" title="Delete scene">&times;</button>` : ''}
            </div>
        `).join('');
    }

    function renderRooms() {
        const chips = [
            { id: 'ALL', name: 'All Rooms', count: state.devices.length, deletable: false },
            ...state.rooms.map(r => ({
                id: String(r.id),
                name: r.name,
                count: state.devices.filter(d => d.roomId === r.id).length,
                deletable: true
            }))
        ];

        roomBar.innerHTML = chips.map(r => `
            <button type="button" class="filter-chip ${state.activeRoomId === r.id ? 'active' : ''}" data-room="${r.id}">
                <span>${escapeHtml(r.name)}</span>
                <span class="chip-count">${r.count}</span>
                ${r.deletable ? `<span class="chip-delete" data-delete-room="${r.id}" title="Delete empty room">&times;</span>` : ''}
            </button>
        `).join('') + `<button type="button" class="filter-chip chip-add" id="addRoomPillBtn">+ Room</button>`;

        roomQuickActions.classList.toggle('hidden', state.activeRoomId === 'ALL');
    }

    function renderTypeFilters() {
        const chips = [
            { key: 'ALL', label: 'All Types', count: state.devices.length, isBuiltIn: true, accent: null },
            ...state.deviceTypes.map(t => ({
                key: t.typeName,
                label: t.typeName,
                count: state.devices.filter(d => d.deviceType === t.typeName).length,
                isBuiltIn: t.isBuiltIn,
                accent: t.accentColor
            }))
        ];

        filterBar.innerHTML = chips.map(c => `
            <button type="button"
                    class="filter-chip ${state.activeTypeFilter === c.key ? 'active' : ''}"
                    data-filter="${escapeHtml(c.key)}"
                    ${c.accent ? `style="--chip-accent:${escapeHtml(c.accent)}"` : ''}>
                ${c.accent ? '<span class="chip-dot"></span>' : ''}
                <span>${escapeHtml(c.label)}</span>
                <span class="chip-count">${c.count}</span>
                ${!c.isBuiltIn ? `<span class="chip-delete" data-delete-type="${escapeHtml(c.key)}" title="Delete custom type">&times;</span>` : ''}
            </button>
        `).join('');
    }

    function renderDevices() {
        const q = state.searchQuery.trim().toLowerCase();
        const filtered = state.devices.filter(d => {
            if (state.activeRoomId !== 'ALL' && String(d.roomId) !== state.activeRoomId) return false;
            if (state.activeTypeFilter !== 'ALL' && d.deviceType !== state.activeTypeFilter) return false;
            if (q && !d.name.toLowerCase().includes(q) && !d.deviceType.toLowerCase().includes(q) && !d.roomName.toLowerCase().includes(q)) return false;
            return true;
        });

        if (state.devices.length === 0) {
            devicesGrid.innerHTML = '';
            emptyState.classList.remove('hidden');
            return;
        }

        emptyState.classList.add('hidden');

        if (filtered.length === 0) {
            devicesGrid.innerHTML = `
                <div class="empty-state" style="grid-column: 1 / -1; margin: 10px auto;">
                    <h2>No matching devices</h2>
                    <p>Try switching rooms/filters or add a new device here.</p>
                </div>`;
            return;
        }

        devicesGrid.innerHTML = filtered.map((d, i) => buildCardHtml(d, i)).join('');
    }

    function buildCardHtml(device, index) {
        const accent = getDeviceAccent(device);
        const pct = ((device.settingValue - device.minSetting) / Math.max(1, device.maxSetting - device.minSetting)) * 100;

        return `
            <article class="device-card ${device.isOn ? 'is-on' : ''}"
                     data-name="${escapeHtml(device.name)}"
                     style="--card-accent:${accent}; animation-delay:${Math.min(index * 40, 240)}ms">
                <div class="card-top">
                    <div class="card-title-group">
                        <h3 class="card-name" title="${escapeHtml(device.name)}">${escapeHtml(device.name)}</h3>
                        <div class="card-type-badge">
                            <span class="card-state-dot"></span>
                            <span class="card-meta-text">${escapeHtml(device.deviceType)}</span>
                            <select class="card-room-select" data-action="move-room" aria-label="Change room">
                                ${state.rooms.map(r => `<option value="${r.id}" ${device.roomId === r.id ? 'selected' : ''}>${escapeHtml(r.name)}</option>`).join('')}
                            </select>
                            <span class="watt-pill">${device.liveWatts}W</span>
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

                <div class="card-controls-row">
                    <button type="button" class="stepper-btn" data-action="step" data-delta="-1" aria-label="Decrease">&minus;</button>
                    <div class="slider-wrap">
                        <input type="range" class="range-slider" data-action="slider"
                               min="${device.minSetting}" max="${device.maxSetting}" value="${device.settingValue}"
                               style="--pct:${pct.toFixed(1)}%" aria-label="${escapeHtml(device.name)} ${escapeHtml(device.settingName)}" />
                        <div class="slider-bounds">
                            <span>${device.minSetting}${escapeHtml(device.settingUnit)}</span>
                            <span>${device.maxSetting}${escapeHtml(device.settingUnit)}</span>
                        </div>
                    </div>
                    <button type="button" class="stepper-btn" data-action="step" data-delta="1" aria-label="Increase">+</button>
                </div>
            </article>`;
    }

    function refreshCardInPlace(device, popMetric = false) {
        const card = devicesGrid.querySelector(`.device-card[data-name="${CSS.escape(device.name)}"]`);
        if (!card) return;

        const accent = getDeviceAccent(device);
        const pct = ((device.settingValue - device.minSetting) / Math.max(1, device.maxSetting - device.minSetting)) * 100;

        card.classList.toggle('is-on', device.isOn);
        card.style.setProperty('--card-accent', accent);
        card.querySelector('.power-switch')?.setAttribute('aria-pressed', String(device.isOn));

        const wattPill = card.querySelector('.watt-pill');
        if (wattPill) wattPill.textContent = `${device.liveWatts}W`;

        const metricNum = card.querySelector('.metric-number');
        if (metricNum) {
            metricNum.textContent = `${device.settingValue}${device.settingUnit}`;
            if (popMetric) {
                metricNum.classList.remove('pop');
                void metricNum.offsetWidth;
                metricNum.classList.add('pop');
                setTimeout(() => metricNum.classList.remove('pop'), 180);
            }
        }

        updateDeviceVisualInPlace(card, device);

        const slider = card.querySelector('.range-slider');
        if (slider) {
            slider.value = String(device.settingValue);
            slider.style.setProperty('--pct', `${pct.toFixed(1)}%`);
        }
    }

    function renderActivity() {
        if (state.activity.length === 0) {
            activityList.innerHTML = '<p style="font-size:0.84rem;color:var(--ink-secondary);text-align:center;padding:24px 0;">No activity recorded yet.</p>';
            return;
        }

        activityList.innerHTML = state.activity.map(item => {
            const dt = new Date(item.timestampUtc);
            const timeStr = dt.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', second: '2-digit' });
            return `
                <div class="activity-item">
                    <span class="activity-dot cat-${escapeHtml(item.category)}"></span>
                    <div class="activity-body">
                        <strong>${escapeHtml(item.targetName)} · ${escapeHtml(item.action)}</strong>
                        <p>${escapeHtml(item.details)}</p>
                        <span class="activity-time">${timeStr}</span>
                    </div>
                </div>`;
        }).join('');
    }

    function renderAutomations() {
        if (state.automations.length === 0) {
            automationsList.innerHTML = '<p style="font-size:0.84rem;color:var(--ink-secondary);text-align:center;padding:20px 0;">No automations scheduled yet.</p>';
            return;
        }

        automationsList.innerHTML = state.automations.map(a => {
            const whenLabel = a.triggerType === 'DailyTime'
                ? `Daily at ${a.timeOfDay}`
                : (a.runAtUtc ? `Timer · ${new Date(a.runAtUtc).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}` : 'Timer');
            return `
                <div class="automation-card ${a.isEnabled ? '' : 'disabled'}" data-auto-id="${a.id}">
                    <div class="automation-meta">
                        <strong>${escapeHtml(a.name)}</strong>
                        <span>${escapeHtml(whenLabel)} · ${escapeHtml(a.actionType)} (${escapeHtml(a.targetName)})</span>
                    </div>
                    <div class="automation-actions">
                        <button type="button" class="mini-pill ${a.isEnabled ? 'mini-pill-sage' : ''}" data-auto-toggle="${a.id}">
                            ${a.isEnabled ? 'Active' : 'Paused'}
                        </button>
                        <button type="button" class="icon-btn danger" data-auto-delete="${a.id}" title="Delete">&times;</button>
                    </div>
                </div>`;
        }).join('');
    }

    function syncAutomationTargetOptions() {
        const action = autoActionSelect.value;
        autoTargetGroup.classList.toggle('hidden', action === 'AllOff');

        if (action === 'RunScene') {
            autoTargetSelect.innerHTML = state.scenes.map(s => `<option value="${escapeHtml(s.name)}">${escapeHtml(s.name)}</option>`).join('');
        } else if (action === 'DeviceOn' || action === 'DeviceOff') {
            autoTargetSelect.innerHTML = state.devices.length > 0
                ? state.devices.map(d => `<option value="${escapeHtml(d.name)}">${escapeHtml(d.name)}</option>`).join('')
                : '<option value="">(No devices yet)</option>';
        }
    }

    // ==================== Modals & Pickers ====================
    function openModal(backdrop, focusEl) {
        backdrop.classList.remove('hidden');
        requestAnimationFrame(() => backdrop.classList.add('open'));
        if (focusEl) setTimeout(() => focusEl.focus(), 90);
    }

    function closeModal(backdrop) {
        backdrop.classList.remove('open');
        setTimeout(() => backdrop.classList.add('hidden'), 240);
    }

    function openAddDeviceModal() {
        formError.classList.add('hidden');
        deviceNameInput.value = '';
        deviceRoomSelect.innerHTML = state.rooms.map(r =>
            `<option value="${r.id}" ${state.activeRoomId === String(r.id) ? 'selected' : ''}>${escapeHtml(r.name)}</option>`
        ).join('');
        renderTypePicker();
        openModal(addModalBackdrop, deviceNameInput);
    }

    function renderTypePicker() {
        typePickerGrid.innerHTML = state.deviceTypes.map(t => {
            const selected = state.selectedTypeForAdd?.typeName === t.typeName;
            return `
                <button type="button" class="type-tile ${selected ? 'selected' : ''}" data-type="${escapeHtml(t.typeName)}" style="--tile-accent:${escapeHtml(t.accentColor)}">
                    <div class="type-tile-head">
                        <span class="type-tile-dot"></span>
                        <span class="type-tile-name">${escapeHtml(t.typeName)}</span>
                    </div>
                    <span class="type-tile-range">${escapeHtml(t.settingName)} (${t.minValue}–${t.maxValue}${escapeHtml(t.unit)})</span>
                </button>`;
        }).join('');
        syncInitialSliderToSelectedType();
    }

    function syncInitialSliderToSelectedType() {
        const t = state.selectedTypeForAdd;
        if (!t) return;
        const mid = Math.round((t.minValue + t.maxValue) / 2);
        initialSettingLabel.textContent = `Initial ${t.settingName} (${t.minValue}–${t.maxValue}${t.unit})`;
        initialSettingSlider.min = String(t.minValue);
        initialSettingSlider.max = String(t.maxValue);
        initialSettingSlider.value = String(mid);
        initialSettingSlider.style.setProperty('--card-accent', t.accentColor);
        initialSettingMin.textContent = `${t.minValue}${t.unit}`;
        initialSettingMax.textContent = `${t.maxValue}${t.unit}`;
        updateInitialSliderReadout();
    }

    function updateInitialSliderReadout() {
        const t = state.selectedTypeForAdd;
        if (!t) return;
        const val = Number(initialSettingSlider.value);
        const pct = ((val - t.minValue) / Math.max(1, t.maxValue - t.minValue)) * 100;
        initialSettingSlider.style.setProperty('--pct', `${pct.toFixed(1)}%`);
        initialSettingReadout.textContent = `${val}${t.unit}`;
        initialSettingReadout.style.color = t.accentColor;
    }

    function renderIconAndColorPickers() {
        const pickerIcons = ['droplet', 'thermometer', 'zap', 'flame', 'speaker', 'lock', 'sun', 'wind', 'fan', 'sliders'];
        iconPickerRow.innerHTML = pickerIcons.map(key => `
            <button type="button" class="icon-choice ${state.selectedNewTypeIcon === key ? 'selected' : ''}" data-icon="${key}" title="${key}">
                <svg viewBox="0 0 24 24" fill="none">${ICON_PATHS[key]}</svg>
            </button>`).join('');

        colorSwatchRow.innerHTML = CURATED_SWATCHES.map(s => `
            <button type="button" class="color-swatch ${state.selectedNewTypeColor === s.hex ? 'selected' : ''}" data-color="${s.hex}" style="--swatch:${s.hex}" title="${s.name}"></button>`).join('');
        updateTypePreview();
    }

    function updateTypePreview() {
        const name = newTypeNameInput.value.trim() || 'Humidifier';
        const setting = newSettingNameInput.value.trim() || 'Humidity';
        const min = newMinInput.value === '' ? '0' : newMinInput.value;
        const max = newMaxInput.value === '' ? '100' : newMaxInput.value;
        const unit = newUnitInput.value.trim();
        const watts = newWattsInput.value || '0';

        typePreviewBanner.style.setProperty('--preview-accent', state.selectedNewTypeColor);
        previewTypeName.textContent = name;
        previewTypeRange.textContent = `${setting} · ${min}–${max}${unit} · ${watts}W`;
        previewIconWrap.innerHTML = `<svg viewBox="0 0 24 24" fill="none">${ICON_PATHS[state.selectedNewTypeIcon] || ICON_PATHS.sliders}</svg>`;
    }

    function openAddTypeModal() {
        typeFormError.classList.add('hidden');
        newTypeNameInput.value = '';
        newSettingNameInput.value = '';
        newMinInput.value = '0';
        newMaxInput.value = '100';
        newUnitInput.value = '%';
        newWattsInput.value = '45';
        updateTypePreview();
        openModal(addTypeModalBackdrop, newTypeNameInput);
    }

    function triggerPowerRipple(card) {
        const ripple = document.createElement('span');
        ripple.className = 'power-ripple';
        card.appendChild(ripple);
        setTimeout(() => ripple.remove(), 680);
    }

    function scheduleSettingSave(device, newVal) {
        device.settingValue = newVal;
        refreshCardInPlace(device, true);

        if (state.sliderTimers.has(device.name)) clearTimeout(state.sliderTimers.get(device.name));
        state.sliderTimers.set(device.name, setTimeout(async () => {
            state.sliderTimers.delete(device.name);
            try {
                const updated = await apiRequest(`/api/devices/${encodeURIComponent(device.name)}/setting`, {
                    method: 'PATCH',
                    body: JSON.stringify({ value: newVal })
                });
                Object.assign(device, updated);
                refreshCardInPlace(device);
            } catch (err) {
                showToast(err.message, 'error');
            }
        }, 160));
    }

    // ==================== Event Bindings ====================
    function bindEvents() {
        themeToggleBtn.addEventListener('click', toggleTheme);
        searchInput.addEventListener('input', () => {
            state.searchQuery = searchInput.value;
            renderDevices();
        });

        // Keyboard shortcuts
        document.addEventListener('keydown', (e) => {
            const tag = document.activeElement?.tagName;
            const typing = tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT';

            if (e.key === 'Escape') {
                [addTypeModalBackdrop, addModalBackdrop, sceneModalBackdrop, roomModalBackdrop, drawerBackdrop, aiStudioBackdrop, mobileModalBackdrop].forEach(b => {
                    if (!b.classList.contains('hidden')) closeModal(b);
                });
                return;
            }

            if (typing) return;
            if (e.key === '/') { e.preventDefault(); searchInput.focus(); }
            else if (e.key.toLowerCase() === 'n') openAddDeviceModal();
            else if (e.key.toLowerCase() === 't') openAddTypeModal();
            else if (e.key.toLowerCase() === 'a') openModal(drawerBackdrop);
            else if (e.key.toLowerCase() === 'i') openModal(aiStudioBackdrop, aiPromptInput);
            else if (e.key.toLowerCase() === 'd') toggleTheme();
        });

        // AI Studio Drawer
        const syncAiKeyVisibility = () => {
            const isBuiltIn = aiProviderSelect.value === 'builtin';
            aiKeyGroup.classList.toggle('hidden', isBuiltIn);
        };
        if (window.AtelierTheme) {
            aiProviderSelect.value = window.AtelierTheme.getSavedProvider();
            aiApiKeyInput.value = window.AtelierTheme.getSavedApiKey();
        }
        syncAiKeyVisibility();

        aiProviderSelect.addEventListener('change', () => {
            window.AtelierTheme?.setSavedProvider(aiProviderSelect.value);
            syncAiKeyVisibility();
        });
        aiApiKeyInput.addEventListener('change', () => {
            window.AtelierTheme?.setSavedApiKey(aiApiKeyInput.value.trim());
        });

        openAiStudioBtn.addEventListener('click', () => {
            aiThemeError.classList.add('hidden');
            openModal(aiStudioBackdrop, aiPromptInput);
        });
        closeAiStudioBtn.addEventListener('click', () => closeModal(aiStudioBackdrop));
        aiStudioBackdrop.addEventListener('click', (e) => { if (e.target === aiStudioBackdrop) closeModal(aiStudioBackdrop); });

        quickVibeChips.addEventListener('click', (e) => {
            const chip = e.target.closest('[data-vibe]');
            if (!chip) return;
            aiPromptInput.value = chip.dataset.vibe;
            aiPromptInput.focus();
        });

        const aiCancelReqBtn = $('aiCancelReqBtn');
        const aiPerfMeta = $('aiPerfMeta');
        const aiImageModeSelect = $('aiImageModeSelect');
        const aiPhotoPickerWrap = $('aiPhotoPickerWrap');
        const aiPhotoPickerGrid = $('aiPhotoPickerGrid');

        if (aiImageModeSelect) {
            aiImageModeSelect.value = localStorage.getItem('atelier-ai-image-mode') || 'auto';
            aiImageModeSelect.addEventListener('change', () => {
                localStorage.setItem('atelier-ai-image-mode', aiImageModeSelect.value);
            });
        }

        const renderPhotoPicker = (candidates, activeUrl) => {
            if (!aiPhotoPickerWrap || !aiPhotoPickerGrid) return;
            if (!candidates || candidates.length <= 1) {
                aiPhotoPickerWrap.classList.add('hidden');
                aiPhotoPickerGrid.innerHTML = '';
                return;
            }
            aiPhotoPickerGrid.innerHTML = candidates.slice(0, 6).map((url, idx) => {
                const isSelected = url === activeUrl;
                const badge = url.startsWith('/generated-bg/') ? 'AI' : `#${idx + 1}`;
                return `
                    <button type="button" class="ai-photo-thumb ${isSelected ? 'active' : ''}" data-pick-bg="${escapeHtml(url)}" title="Click to set as background">
                        <img src="${escapeHtml(url)}" alt="Backdrop option ${idx + 1}" loading="lazy" />
                        <span>${badge}</span>
                    </button>`;
            }).join('');
            aiPhotoPickerWrap.classList.remove('hidden');
        };

        aiPhotoPickerGrid?.addEventListener('click', async (e) => {
            const btn = e.target.closest('[data-pick-bg]');
            if (!btn) return;
            const pickedUrl = btn.dataset.pickBg;
            try {
                const updated = await apiRequest('/api/theme/background', {
                    method: 'POST',
                    body: JSON.stringify({ imageUrl: pickedUrl })
                });
                state.themeState = updated;
                window.AtelierTheme?.apply(updated.activeTheme, updated.isDefault);
                aiPhotoPickerGrid.querySelectorAll('.ai-photo-thumb').forEach(el => {
                    el.classList.toggle('active', el.dataset.pickBg === pickedUrl);
                });
                showToast('Background swapped!', 'success');
            } catch (err) {
                showToast(err.message, 'error');
            }
        });

        aiCancelReqBtn?.addEventListener('click', () => {
            if (state.aiAbortController) {
                state.aiAbortController.abort();
                state.aiAbortController = null;
            }
        });

        aiThemeForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            aiThemeError.classList.add('hidden');
            const prompt = aiPromptInput.value.trim();
            if (!prompt) {
                aiThemeError.textContent = 'Please describe the style you want.';
                aiThemeError.classList.remove('hidden');
                return;
            }

            if (state.aiAbortController) state.aiAbortController.abort();
            state.aiAbortController = new AbortController();

            aiApplyBtn.disabled = true;
            aiApplyBtn.textContent = 'Designing…';
            aiCancelReqBtn?.classList.remove('hidden');
            try {
                const themeState = await apiRequest('/api/theme/ai', {
                    method: 'POST',
                    signal: state.aiAbortController.signal,
                    body: JSON.stringify({
                        prompt,
                        provider: aiProviderSelect.value,
                        apiKey: aiApiKeyInput.value.trim() || null,
                        imageMode: aiImageModeSelect?.value || 'auto'
                    })
                });
                state.themeState = themeState;
                window.AtelierTheme?.apply(themeState.activeTheme, themeState.isDefault);
                renderThemeHistory();
                renderPhotoPicker(themeState.photoCandidates || [], themeState.activeTheme?.backgroundImageUrl || '');

                const timingText = themeState.elapsedMs != null
                    ? `${themeState.elapsedMs >= 1000 ? (themeState.elapsedMs / 1000).toFixed(2) + 's' : themeState.elapsedMs + 'ms'} · ${themeState.modelUsed || 'ai'}`
                    : '';
                const imgMeta = themeState.imageSource
                    ? ` · ${themeState.imageSource}${themeState.imageDecisionReason ? ` (${themeState.imageDecisionReason})` : ''}`
                    : '';
                if (aiPerfMeta && (timingText || imgMeta)) {
                    aiPerfMeta.textContent = `Completed in ${timingText}${imgMeta}`;
                    aiPerfMeta.classList.remove('hidden');
                }
                const summary = themeState.activeTheme.summary || `Applied '${themeState.activeTheme.name}'!`;
                showToast(timingText ? `${summary} (${timingText})` : summary, 'success');
            } catch (err) {
                if (err.name === 'AbortError') {
                    showToast('AI request cancelled', 'info');
                } else {
                    aiThemeError.textContent = err.message;
                    aiThemeError.classList.remove('hidden');
                }
            } finally {
                state.aiAbortController = null;
                aiApplyBtn.disabled = false;
                aiApplyBtn.textContent = 'Transform UI';
                aiCancelReqBtn?.classList.add('hidden');
            }
        });

        aiResetBtn.addEventListener('click', async () => {
            try {
                const themeState = await apiRequest('/api/theme/reset', { method: 'POST' });
                state.themeState = themeState;
                window.AtelierTheme?.apply(themeState.activeTheme, themeState.isDefault);
                renderThemeHistory();
                renderPhotoPicker([], '');
                aiPerfMeta?.classList.add('hidden');
                showToast('Reset UI to default Atelier theme', 'info');
            } catch (err) {
                showToast(err.message, 'error');
            }
        });

        aiHistoryList.addEventListener('click', async (e) => {
            const btn = e.target.closest('[data-restore-theme]');
            if (!btn) return;
            try {
                const themeState = await apiRequest(`/api/theme/restore/${btn.dataset.restoreTheme}`, { method: 'POST' });
                state.themeState = themeState;
                window.AtelierTheme?.apply(themeState.activeTheme, themeState.isDefault);
                renderThemeHistory();
                renderPhotoPicker([], '');
                showToast(`Restored '${themeState.activeTheme.name}'`, 'success');
            } catch (err) {
                showToast(err.message, 'error');
            }
        });

        // Mobile App Modal + QR Code
        openMobileModalBtn.addEventListener('click', async () => {
            openModal(mobileModalBackdrop);
            let url = `${location.origin}/mobile/`;
            try {
                const info = await apiRequest('/api/network-info');
                url = info.lanMobileUrl || info.localMobileUrl || url;
            } catch { /* fallback to location.origin */ }
            lanMobileUrl.textContent = url;
            const qrImg = $('mobileQrImg');
            if (qrImg) {
                qrImg.src = `https://api.qrserver.com/v1/create-qr-code/?size=180x180&margin=6&data=${encodeURIComponent(url)}`;
            }
        });
        closeMobileModalBtn.addEventListener('click', () => closeModal(mobileModalBackdrop));
        cancelMobileModalBtn.addEventListener('click', () => closeModal(mobileModalBackdrop));
        mobileModalBackdrop.addEventListener('click', (e) => { if (e.target === mobileModalBackdrop) closeModal(mobileModalBackdrop); });
        copyMobileUrlBtn.addEventListener('click', async () => {
            try {
                await navigator.clipboard.writeText(lanMobileUrl.textContent);
                showToast('Copied Mobile App URL!', 'success');
            } catch {
                showToast('Select and copy the URL manually.', 'info');
            }
        });

        // Import JSON Backup
        const importBtn = $('importBackupBtn');
        const importInput = $('importBackupInput');
        if (importBtn && importInput) {
            importBtn.addEventListener('click', () => importInput.click());
            importInput.addEventListener('change', async () => {
                const file = importInput.files?.[0];
                importInput.value = '';
                if (!file) return;
                try {
                    const text = await file.text();
                    const parsed = JSON.parse(text);
                    const res = await apiRequest('/api/import', { method: 'POST', body: JSON.stringify(parsed) });
                    showToast(`Imported ${res.devicesAdded} device(s), ${res.roomsAdded} room(s), ${res.typesAdded} type(s)!`, 'success');
                    await loadAllState();
                } catch (err) {
                    showToast(`Import failed: ${err.message}`, 'error');
                }
            });
        }

        // Voice Control (Web Speech API — Turkish & English)
        const voiceBtn = $('voiceCmdBtn');
        if (voiceBtn) {
            const SpeechRec = window.SpeechRecognition || window.webkitSpeechRecognition;
            voiceBtn.addEventListener('click', () => {
                if (!SpeechRec) {
                    showToast('Voice control requires Chrome or Edge browser.', 'info');
                    return;
                }
                const rec = new SpeechRec();
                rec.lang = navigator.language || 'tr-TR';
                rec.interimResults = false;
                rec.maxAlternatives = 1;
                voiceBtn.classList.add('btn-voice-listening');
                showToast('Listening… Say a scene or device command', 'info');

                rec.onresult = async (ev) => {
                    const transcript = (ev.results[0]?.[0]?.transcript || '').trim();
                    if (!transcript) return;
                    await handleVoiceCommand(transcript);
                };
                rec.onerror = (ev) => showToast(`Voice error: ${ev.error}`, 'error');
                rec.onend = () => voiceBtn.classList.remove('btn-voice-listening');
                rec.start();
            });
        }

        // Room Transfer on Device Card
        devicesGrid.addEventListener('change', async (e) => {
            const sel = e.target.closest('[data-action="move-room"]');
            if (!sel) return;
            const card = sel.closest('.device-card');
            if (!card) return;
            const name = card.dataset.name;
            try {
                const updated = await apiRequest(`/api/devices/${encodeURIComponent(name)}/room`, {
                    method: 'PATCH',
                    body: JSON.stringify({ roomId: Number(sel.value) })
                });
                showToast(`Moved '${updated.name}' to ${updated.roomName}`, 'success');
                await loadAllState();
            } catch (err) {
                showToast(err.message, 'error');
            }
        });

        // Drawer
        openDrawerBtn.addEventListener('click', () => openModal(drawerBackdrop));
        closeDrawerBtn.addEventListener('click', () => closeModal(drawerBackdrop));
        drawerBackdrop.addEventListener('click', (e) => { if (e.target === drawerBackdrop) closeModal(drawerBackdrop); });

        document.querySelectorAll('.drawer-tab').forEach(tab => {
            tab.addEventListener('click', () => {
                document.querySelectorAll('.drawer-tab').forEach(t => t.classList.remove('active'));
                tab.classList.add('active');
                const target = tab.dataset.drawerTab;
                drawerTabActivity.classList.toggle('hidden', target !== 'activity');
                drawerTabAutomations.classList.toggle('hidden', target !== 'automations');
            });
        });

        clearActivityBtn.addEventListener('click', async () => {
            await apiRequest('/api/activity', { method: 'DELETE' });
            state.activity = [];
            renderActivity();
            showToast('Activity log cleared', 'info');
        });

        autoTriggerSelect.addEventListener('change', () => {
            const isDaily = autoTriggerSelect.value === 'DailyTime';
            autoDelayGroup.classList.toggle('hidden', isDaily);
            autoTimeGroup.classList.toggle('hidden', !isDaily);
        });

        autoActionSelect.addEventListener('change', syncAutomationTargetOptions);

        automationForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            autoFormError.classList.add('hidden');
            try {
                await apiRequest('/api/automations', {
                    method: 'POST',
                    body: JSON.stringify({
                        name: autoNameInput.value.trim(),
                        triggerType: autoTriggerSelect.value,
                        timeOfDay: autoTriggerSelect.value === 'DailyTime' ? autoTimeInput.value : null,
                        delayMinutes: autoTriggerSelect.value === 'Countdown' ? Number(autoDelayInput.value) : null,
                        actionType: autoActionSelect.value,
                        targetName: autoActionSelect.value === 'AllOff' ? '' : autoTargetSelect.value
                    })
                });
                autoNameInput.value = '';
                showToast('Automation created!', 'success');
                await loadAllState(true);
            } catch (err) {
                autoFormError.textContent = err.message;
                autoFormError.classList.remove('hidden');
            }
        });

        automationsList.addEventListener('click', async (e) => {
            const toggleBtn = e.target.closest('[data-auto-toggle]');
            if (toggleBtn) {
                await apiRequest(`/api/automations/${toggleBtn.dataset.autoToggle}/toggle`, { method: 'POST' });
                await loadAllState(true);
                return;
            }
            const delBtn = e.target.closest('[data-auto-delete]');
            if (delBtn) {
                await apiRequest(`/api/automations/${delBtn.dataset.autoDelete}`, { method: 'DELETE' });
                showToast('Automation deleted', 'info');
                await loadAllState(true);
            }
        });

        // Modals Open/Close
        openAddModalBtn.addEventListener('click', openAddDeviceModal);
        emptyAddBtn.addEventListener('click', openAddDeviceModal);
        $('floatingAddDeviceBtn')?.addEventListener('click', openAddDeviceModal);
        $('aboveGridAddBtn')?.addEventListener('click', openAddDeviceModal);
        closeAddModalBtn.addEventListener('click', () => closeModal(addModalBackdrop));
        cancelAddModalBtn.addEventListener('click', () => closeModal(addModalBackdrop));
        addModalBackdrop.addEventListener('click', (e) => { if (e.target === addModalBackdrop) closeModal(addModalBackdrop); });
        inlineNewTypeBtn.addEventListener('click', () => { closeModal(addModalBackdrop); setTimeout(openAddTypeModal, 180); });

        openAddTypeModalBtn.addEventListener('click', openAddTypeModal);
        emptyAddTypeBtn.addEventListener('click', openAddTypeModal);
        closeAddTypeModalBtn.addEventListener('click', () => closeModal(addTypeModalBackdrop));
        cancelAddTypeModalBtn.addEventListener('click', () => closeModal(addTypeModalBackdrop));
        addTypeModalBackdrop.addEventListener('click', (e) => { if (e.target === addTypeModalBackdrop) closeModal(addTypeModalBackdrop); });

        openSaveSceneBtn.addEventListener('click', () => {
            sceneFormError.classList.add('hidden');
            sceneNameInput.value = '';
            sceneDescInput.value = '';
            openModal(sceneModalBackdrop, sceneNameInput);
        });
        closeSceneModalBtn.addEventListener('click', () => closeModal(sceneModalBackdrop));
        cancelSceneModalBtn.addEventListener('click', () => closeModal(sceneModalBackdrop));
        sceneModalBackdrop.addEventListener('click', (e) => { if (e.target === sceneModalBackdrop) closeModal(sceneModalBackdrop); });

        closeRoomModalBtn.addEventListener('click', () => closeModal(roomModalBackdrop));
        cancelRoomModalBtn.addEventListener('click', () => closeModal(roomModalBackdrop));
        roomModalBackdrop.addEventListener('click', (e) => { if (e.target === roomModalBackdrop) closeModal(roomModalBackdrop); });

        // Type & Preview inputs
        typePickerGrid.addEventListener('click', (e) => {
            const tile = e.target.closest('.type-tile');
            if (!tile) return;
            state.selectedTypeForAdd = state.deviceTypes.find(t => t.typeName === tile.dataset.type) || null;
            renderTypePicker();
        });
        initialSettingSlider.addEventListener('input', updateInitialSliderReadout);

        [newTypeNameInput, newSettingNameInput, newMinInput, newMaxInput, newUnitInput, newWattsInput].forEach(el => el.addEventListener('input', updateTypePreview));
        iconPickerRow.addEventListener('click', (e) => {
            const btn = e.target.closest('.icon-choice');
            if (!btn) return;
            state.selectedNewTypeIcon = btn.dataset.icon;
            renderIconAndColorPickers();
        });
        colorSwatchRow.addEventListener('click', (e) => {
            const btn = e.target.closest('.color-swatch');
            if (!btn) return;
            state.selectedNewTypeColor = btn.dataset.color;
            renderIconAndColorPickers();
        });

        // Forms Submit
        addDeviceForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            formError.classList.add('hidden');
            try {
                const created = await apiRequest('/api/devices', {
                    method: 'POST',
                    body: JSON.stringify({
                        name: deviceNameInput.value.trim(),
                        deviceType: state.selectedTypeForAdd?.typeName || '',
                        initialSetting: Number(initialSettingSlider.value),
                        roomId: deviceRoomSelect.value ? Number(deviceRoomSelect.value) : null
                    })
                });
                closeModal(addModalBackdrop);
                showToast(`Added '${created.name}' in ${created.roomName}`, 'success');
                await loadAllState();
            } catch (err) {
                formError.textContent = err.message;
                formError.classList.remove('hidden');
            }
        });

        addTypeForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            typeFormError.classList.add('hidden');
            try {
                const created = await apiRequest('/api/device-types', {
                    method: 'POST',
                    body: JSON.stringify({
                        typeName: newTypeNameInput.value.trim(),
                        settingName: newSettingNameInput.value.trim(),
                        minValue: Number(newMinInput.value),
                        maxValue: Number(newMaxInput.value),
                        unit: newUnitInput.value.trim(),
                        icon: state.selectedNewTypeIcon,
                        accentColor: state.selectedNewTypeColor,
                        powerWatts: Number(newWattsInput.value)
                    })
                });
                state.selectedTypeForAdd = created;
                closeModal(addTypeModalBackdrop);
                showToast(`Created device type '${created.typeName}'`, 'success');
                await loadAllState();
            } catch (err) {
                typeFormError.textContent = err.message;
                typeFormError.classList.remove('hidden');
            }
        });

        saveSceneForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            sceneFormError.classList.add('hidden');
            try {
                const created = await apiRequest('/api/scenes/snapshot', {
                    method: 'POST',
                    body: JSON.stringify({
                        name: sceneNameInput.value.trim(),
                        description: sceneDescInput.value.trim(),
                        icon: 'sparkles',
                        accentColor: '#D95338'
                    })
                });
                closeModal(sceneModalBackdrop);
                showToast(`Saved scene '${created.name}'`, 'success');
                await loadAllState(true);
            } catch (err) {
                sceneFormError.textContent = err.message;
                sceneFormError.classList.remove('hidden');
            }
        });

        addRoomForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            roomFormError.classList.add('hidden');
            try {
                const created = await apiRequest('/api/rooms', {
                    method: 'POST',
                    body: JSON.stringify({ name: roomNameInput.value.trim(), icon: 'home' })
                });
                closeModal(roomModalBackdrop);
                showToast(`Added room '${created.name}'`, 'success');
                await loadAllState();
            } catch (err) {
                roomFormError.textContent = err.message;
                roomFormError.classList.remove('hidden');
            }
        });

        // Scenes clicks
        scenesRow.addEventListener('click', async (e) => {
            const delBtn = e.target.closest('[data-delete-scene]');
            if (delBtn) {
                e.stopPropagation();
                try {
                    await apiRequest(`/api/scenes/${delBtn.dataset.deleteScene}`, { method: 'DELETE' });
                    showToast('Deleted custom scene', 'info');
                    await loadAllState(true);
                } catch (err) { showToast(err.message, 'error'); }
                return;
            }

            const card = e.target.closest('.scene-card');
            if (!card) return;
            card.classList.remove('firing');
            void card.offsetWidth;
            card.classList.add('firing');

            try {
                const res = await apiRequest(`/api/scenes/${card.dataset.sceneId}/execute`, { method: 'POST' });
                showToast(`Activated '${res.sceneName}' (${res.affectedDevices} device(s))`, 'success');
                await loadAllState(true);
            } catch (err) { showToast(err.message, 'error'); }
        });

        // Room bar clicks
        roomBar.addEventListener('click', async (e) => {
            if (e.target.closest('#addRoomPillBtn')) {
                roomFormError.classList.add('hidden');
                roomNameInput.value = '';
                openModal(roomModalBackdrop, roomNameInput);
                return;
            }

            const delBtn = e.target.closest('[data-delete-room]');
            if (delBtn) {
                e.stopPropagation();
                try {
                    await apiRequest(`/api/rooms/${delBtn.dataset.deleteRoom}`, { method: 'DELETE' });
                    if (state.activeRoomId === delBtn.dataset.deleteRoom) state.activeRoomId = 'ALL';
                    showToast('Removed room', 'info');
                    await loadAllState();
                } catch (err) { showToast(err.message, 'error'); }
                return;
            }

            const chip = e.target.closest('[data-room]');
            if (!chip) return;
            state.activeRoomId = chip.dataset.room;
            renderRooms();
            renderDevices();
        });

        roomOnBtn.addEventListener('click', async () => {
            if (state.activeRoomId === 'ALL') return;
            const res = await apiRequest(`/api/rooms/${state.activeRoomId}/power`, { method: 'POST', body: JSON.stringify({ isOn: true }) });
            showToast(`Turned ON ${res.affectedDevices} device(s) in room`, 'success');
            await loadAllState(true);
        });

        roomOffBtn.addEventListener('click', async () => {
            if (state.activeRoomId === 'ALL') return;
            const res = await apiRequest(`/api/rooms/${state.activeRoomId}/power`, { method: 'POST', body: JSON.stringify({ isOn: false }) });
            showToast(`Turned OFF ${res.affectedDevices} device(s) in room`, 'info');
            await loadAllState(true);
        });

        // Type filter bar clicks
        filterBar.addEventListener('click', async (e) => {
            const delBtn = e.target.closest('[data-delete-type]');
            if (delBtn) {
                e.stopPropagation();
                const typeName = delBtn.dataset.deleteType;
                try {
                    await apiRequest(`/api/device-types/${encodeURIComponent(typeName)}`, { method: 'DELETE' });
                    if (state.activeTypeFilter === typeName) state.activeTypeFilter = 'ALL';
                    showToast(`Deleted custom type '${typeName}'`, 'info');
                    await loadAllState();
                } catch (err) { showToast(err.message, 'error'); }
                return;
            }

            const chip = e.target.closest('.filter-chip');
            if (!chip) return;
            state.activeTypeFilter = chip.dataset.filter;
            renderTypeFilters();
            renderDevices();
        });

        // All Off
        allOffBtn.addEventListener('click', async () => {
            const res = await apiRequest('/api/devices/all-power', { method: 'POST', body: JSON.stringify({ isOn: false }) });
            showToast(`Turned off ${res.affectedDevices} device(s)`, 'info');
            await loadAllState(true);
        });

        // rAF-Throttled 3D Card Tilt & Spotlight (zero layout thrashing)
        devicesGrid.addEventListener('mousemove', (e) => {
            const card = e.target.closest('.device-card');
            if (!card) return;
            const clientX = e.clientX;
            const clientY = e.clientY;
            const onRange = Boolean(e.target.closest('input[type="range"]'));

            if (state.tiltRafId) return;
            state.tiltRafId = requestAnimationFrame(() => {
                state.tiltRafId = null;
                const rect = card.getBoundingClientRect();
                card.style.setProperty('--mx', `${clientX - rect.left}px`);
                card.style.setProperty('--my', `${clientY - rect.top}px`);

                if (onRange) {
                    card.style.transform = 'translateY(-3px)';
                    return;
                }
                const rx = (((clientY - rect.top) / rect.height - 0.5) * -5.5).toFixed(2);
                const ry = (((clientX - rect.left) / rect.width - 0.5) * 5.5).toFixed(2);
                card.style.transform = `translateY(-4px) rotateX(${rx}deg) rotateY(${ry}deg)`;
            });
        });

        devicesGrid.addEventListener('mouseout', (e) => {
            const card = e.target.closest('.device-card');
            if (!card || card.contains(e.relatedTarget)) return;
            card.style.transform = '';
        });

        // Card clicks (Toggle, Stepper, Delete)
        devicesGrid.addEventListener('click', async (e) => {
            const btn = e.target.closest('[data-action]');
            if (!btn) return;
            const card = btn.closest('.device-card');
            if (!card) return;
            const name = card.dataset.name;
            const device = state.devices.find(d => d.name === name);
            if (!device) return;

            if (btn.dataset.action === 'toggle') {
                device.isOn = !device.isOn;
                refreshCardInPlace(device);
                triggerPowerRipple(card);
                renderStats();
                try {
                    const updated = await apiRequest(`/api/devices/${encodeURIComponent(name)}/toggle`, { method: 'POST' });
                    Object.assign(device, updated);
                    refreshCardInPlace(device);
                } catch (err) {
                    device.isOn = !device.isOn;
                    refreshCardInPlace(device);
                    showToast(err.message, 'error');
                }
            } else if (btn.dataset.action === 'step') {
                const clamped = Math.min(device.maxSetting, Math.max(device.minSetting, device.settingValue + Number(btn.dataset.delta)));
                if (clamped !== device.settingValue) scheduleSettingSave(device, clamped);
            } else if (btn.dataset.action === 'delete') {
                card.classList.add('removing');
                try {
                    await apiRequest(`/api/devices/${encodeURIComponent(name)}`, { method: 'DELETE' });
                    setTimeout(() => loadAllState(), 220);
                    showToast(`Removed '${name}'`, 'info');
                } catch (err) {
                    card.classList.remove('removing');
                    showToast(err.message, 'error');
                }
            }
        });

        devicesGrid.addEventListener('input', (e) => {
            const slider = e.target.closest('[data-action="slider"]');
            if (!slider) return;
            const card = slider.closest('.device-card');
            const device = state.devices.find(d => d.name === card?.dataset.name);
            if (device) scheduleSettingSave(device, Number(slider.value));
        });
    }

    async function handleVoiceCommand(transcript) {
        const lower = transcript.toLowerCase();
        try {
            if (lower.includes('hepsini kapat') || lower.includes('all off') || lower.includes('turn off all')) {
                await apiRequest('/api/devices/all-power', { method: 'POST', body: JSON.stringify({ isOn: false }) });
                showToast(`Voice "${transcript}" -> All devices OFF`, 'success');
                await loadAllState(true);
                return;
            }
            if (lower.includes('hepsini aç') || lower.includes('all on') || lower.includes('turn on all')) {
                await apiRequest('/api/devices/all-power', { method: 'POST', body: JSON.stringify({ isOn: true }) });
                showToast(`Voice "${transcript}" -> All devices ON`, 'success');
                await loadAllState(true);
                return;
            }

            const matchedScene = state.scenes.find(s => lower.includes(s.name.toLowerCase()));
            if (matchedScene) {
                await apiRequest(`/api/scenes/${matchedScene.id}/execute`, { method: 'POST' });
                showToast(`Voice "${transcript}" -> Scene '${matchedScene.name}'`, 'success');
                await loadAllState(true);
                return;
            }

            const matchedDevice = state.devices.find(d => lower.includes(d.name.toLowerCase()));
            if (matchedDevice) {
                const numMatch = lower.match(/\b(\d{1,3})\b/);
                if (numMatch) {
                    const val = Number(numMatch[1]);
                    await apiRequest(`/api/devices/${encodeURIComponent(matchedDevice.name)}/setting`, {
                        method: 'PATCH',
                        body: JSON.stringify({ value: val })
                    });
                    showToast(`Voice "${transcript}" -> ${matchedDevice.name} = ${val}${matchedDevice.settingUnit}`, 'success');
                } else if (lower.includes('kapat') || lower.includes('off')) {
                    await apiRequest(`/api/devices/${encodeURIComponent(matchedDevice.name)}/power`, {
                        method: 'PATCH',
                        body: JSON.stringify({ isOn: false })
                    });
                    showToast(`Voice "${transcript}" -> ${matchedDevice.name} OFF`, 'success');
                } else if (lower.includes('aç') || lower.includes('on')) {
                    await apiRequest(`/api/devices/${encodeURIComponent(matchedDevice.name)}/power`, {
                        method: 'PATCH',
                        body: JSON.stringify({ isOn: true })
                    });
                    showToast(`Voice "${transcript}" -> ${matchedDevice.name} ON`, 'success');
                } else {
                    await apiRequest(`/api/devices/${encodeURIComponent(matchedDevice.name)}/toggle`, { method: 'POST' });
                    showToast(`Voice "${transcript}" -> Toggled ${matchedDevice.name}`, 'success');
                }
                await loadAllState(true);
                return;
            }

            showToast(`Heard "${transcript}" — no matching scene or device`, 'info');
        } catch (err) {
            showToast(err.message, 'error');
        }
    }

    function showToast(message, type = 'info') {
        const toast = document.createElement('div');
        toast.className = `toast toast-${type}`;
        toast.textContent = message;
        toastContainer.appendChild(toast);
        setTimeout(() => {
            toast.classList.add('leaving');
            setTimeout(() => toast.remove(), 240);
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
