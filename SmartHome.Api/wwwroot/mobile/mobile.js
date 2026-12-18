(() => {
    const state = {
        rooms: [],
        types: [],
        devices: [],
        scenes: [],
        energy: null,
        activity: [],
        themeState: null,
        activeRoomId: 'ALL',
        timers: new Map(),
        toastTimer: null
    };

    const $ = (id) => document.getElementById(id);

    if ('serviceWorker' in navigator) {
        navigator.serviceWorker.register('/mobile/sw.js').catch(() => {});
    }

    async function api(url, opts = {}) {
        const res = await fetch(url, {
            headers: { 'Content-Type': 'application/json', ...(opts.headers || {}) },
            ...opts
        });
        if (res.status === 204) return null;
        const data = await res.json().catch(() => null);
        if (!res.ok) throw new Error(data?.error || `Error ${res.status}`);
        return data;
    }

    function toast(msg) {
        const el = $('mToast');
        el.textContent = msg;
        el.classList.remove('hidden');
        clearTimeout(state.toastTimer);
        state.toastTimer = setTimeout(() => el.classList.add('hidden'), 2400);
    }

    async function loadAll() {
        try {
            const boot = await api('/api/bootstrap');
            state.rooms = boot.rooms;
            state.types = boot.deviceTypes;
            state.devices = boot.devices;
            state.scenes = boot.scenes;
            state.energy = boot.energy;
            state.activity = boot.activity;
            state.themeState = boot.theme;

            window.AtelierTheme?.apply(boot.theme.activeTheme, boot.theme.isDefault);
            renderAll();
        } catch (err) {
            $('mLiveDot').classList.add('offline');
            toast(err.message);
        }
    }

    function connectSse() {
        const es = new EventSource('/api/events');
        es.addEventListener('connected', () => $('mLiveDot').classList.remove('offline'));
        es.addEventListener('state', () => loadAll());
        es.onerror = () => $('mLiveDot').classList.add('offline');
    }

    function renderAll() {
        const active = state.devices.filter(d => d.isOn).length;
        const watts = state.energy?.totalLiveWatts || 0;
        $('mStatActive').textContent = active;
        $('mStatTotal').textContent = state.devices.length;
        $('mStatWatts').textContent = watts >= 1000 ? `${(watts / 1000).toFixed(1)}kW` : `${watts}W`;
        $('mEnergyPill').textContent = `${watts} W · Live Sync`;

        // Rooms
        $('mRoomChips').innerHTML = [
            { id: 'ALL', name: 'All Rooms' },
            ...state.rooms.map(r => ({ id: String(r.id), name: r.name }))
        ].map(r => `<button type="button" class="m-chip ${state.activeRoomId === r.id ? 'active' : ''}" data-room="${r.id}">${esc(r.name)}</button>`).join('');

        // Devices
        const filtered = state.activeRoomId === 'ALL'
            ? state.devices
            : state.devices.filter(d => String(d.roomId) === state.activeRoomId);

        $('mDevicesList').innerHTML = filtered.length === 0
            ? '<div class="m-card" style="text-align:center;color:var(--ink-secondary);">No devices in this room yet. Tap + above to add one!</div>'
            : filtered.map(d => `
                <article class="m-device-card ${d.isOn ? 'is-on' : ''}" data-name="${esc(d.name)}">
                    <div class="m-dev-top">
                        <div>
                            <div class="m-dev-name">${esc(d.name)}</div>
                            <div class="m-dev-sub">${esc(d.deviceType)} · ${esc(d.roomName)} · ${d.liveWatts}W</div>
                        </div>
                        <button type="button" class="m-switch" data-act="toggle" aria-label="Toggle"></button>
                    </div>
                    <div class="m-slider-row">
                        <input type="range" class="m-slider" data-act="slider" min="${d.minSetting}" max="${d.maxSetting}" value="${d.settingValue}" />
                        <span class="m-dev-val">${d.settingValue}${esc(d.settingUnit)}</span>
                    </div>
                </article>`).join('');

        // Scenes
        $('mScenesGrid').innerHTML = state.scenes.map(s => `
            <button type="button" class="m-scene-tile" data-scene="${s.id}">
                <strong>${esc(s.name)}</strong>
                <span>${esc(s.description)}</span>
            </button>`).join('');

        // Theme History (Max 5)
        const hist = state.themeState?.history || [];
        $('mHistoryCount').textContent = `${hist.length} / 5`;
        $('mHistoryList').innerHTML = hist.length === 0
            ? '<div class="m-card" style="text-align:center;color:var(--ink-secondary);font-size:0.84rem;">No theme changes yet.</div>'
            : hist.map(h => {
                const c = h.config || {};
                return `
                    <div class="m-hist-item ${h.isActive ? 'active' : ''}">
                        <div class="m-hist-top">
                            <strong>${esc(h.themeName)}</strong>
                            <div class="m-swatches">
                                <span style="background:${esc(c.bgCanvas || '#fff')}"></span>
                                <span style="background:${esc(c.bgCard || '#fff')}"></span>
                                <span style="background:${esc(c.brandPrimary || '#d95338')}"></span>
                                <span style="background:${esc(c.brandSage || '#237a65')}"></span>
                            </div>
                        </div>
                        <p class="m-hist-prompt">"${esc(h.prompt)}"</p>
                        <div class="m-hist-foot">
                            <span>${esc(h.provider)} · ${new Date(h.createdAtUtc).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}</span>
                            ${h.isActive
                                ? '<span class="m-pill-btn m-pill-primary">Active</span>'
                                : `<button type="button" class="m-pill-btn" data-restore="${h.id}">Restore</button>`}
                        </div>
                    </div>`;
            }).join('');

        // Activity
        $('mActivityList').innerHTML = state.activity.length === 0
            ? '<div class="m-card" style="text-align:center;color:var(--ink-secondary);font-size:0.84rem;">No activity yet.</div>'
            : state.activity.map(a => `
                <div class="m-card" style="padding:12px 14px;">
                    <strong style="font-size:0.86rem;">${esc(a.targetName)} · ${esc(a.action)}</strong>
                    <div style="font-size:0.78rem;color:var(--ink-secondary);margin-top:2px;">${esc(a.details)}</div>
                    <div style="font-size:0.7rem;color:var(--ink-secondary);opacity:0.75;margin-top:4px;">${new Date(a.timestampUtc).toLocaleTimeString()}</div>
                </div>`).join('');
    }

    function bindEvents() {
        // Bottom Nav
        document.querySelectorAll('.m-nav-item').forEach(btn => {
            btn.addEventListener('click', () => {
                document.querySelectorAll('.m-nav-item').forEach(b => b.classList.remove('active'));
                btn.classList.add('active');
                document.querySelectorAll('.m-tab-view').forEach(v => v.classList.add('hidden'));
                $(btn.dataset.tab).classList.remove('hidden');
            });
        });

        $('mRoomChips').addEventListener('click', (e) => {
            const chip = e.target.closest('[data-room]');
            if (!chip) return;
            state.activeRoomId = chip.dataset.room;
            renderAll();
        });

        $('mAllOffBtn').addEventListener('click', async () => {
            await api('/api/devices/all-power', { method: 'POST', body: JSON.stringify({ isOn: false }) });
            toast('All devices turned off');
            loadAll();
        });

        $('mDevicesList').addEventListener('click', async (e) => {
            const btn = e.target.closest('[data-act="toggle"]');
            if (!btn) return;
            const name = btn.closest('.m-device-card').dataset.name;
            await api(`/api/devices/${encodeURIComponent(name)}/toggle`, { method: 'POST' });
            loadAll();
        });

        $('mDevicesList').addEventListener('input', (e) => {
            const slider = e.target.closest('[data-act="slider"]');
            if (!slider) return;
            const card = slider.closest('.m-device-card');
            const name = card.dataset.name;
            const dev = state.devices.find(d => d.name === name);
            if (!dev) return;
            const val = Number(slider.value);
            card.querySelector('.m-dev-val').textContent = `${val}${dev.settingUnit}`;

            clearTimeout(state.timers.get(name));
            state.timers.set(name, setTimeout(async () => {
                await api(`/api/devices/${encodeURIComponent(name)}/setting`, {
                    method: 'PATCH',
                    body: JSON.stringify({ value: val })
                });
            }, 180));
        });

        $('mScenesGrid').addEventListener('click', async (e) => {
            const btn = e.target.closest('[data-scene]');
            if (!btn) return;
            const res = await api(`/api/scenes/${btn.dataset.scene}/execute`, { method: 'POST' });
            toast(`Activated '${res.sceneName}'`);
            loadAll();
        });

        $('mQuickSnapshotBtn').addEventListener('click', async () => {
            const name = prompt('Name for this scene snapshot:');
            if (!name) return;
            try {
                await api('/api/scenes/snapshot', { method: 'POST', body: JSON.stringify({ name }) });
                toast(`Saved scene '${name}'`);
                loadAll();
            } catch (err) { toast(err.message); }
        });

        // AI Studio in Mobile
        const syncKey = () => $('mAiKeyWrap').classList.toggle('hidden', $('mAiProvider').value === 'builtin');
        if (window.AtelierTheme) {
            $('mAiProvider').value = window.AtelierTheme.getSavedProvider();
            $('mAiKey').value = window.AtelierTheme.getSavedApiKey();
        }
        syncKey();

        $('mAiProvider').addEventListener('change', () => {
            window.AtelierTheme?.setSavedProvider($('mAiProvider').value);
            syncKey();
        });
        $('mAiKey').addEventListener('change', () => window.AtelierTheme?.setSavedApiKey($('mAiKey').value.trim()));

        $('mVibesRow').addEventListener('click', (e) => {
            const b = e.target.closest('[data-vibe]');
            if (b) $('mAiPrompt').value = b.dataset.vibe;
        });

        $('mAiForm').addEventListener('submit', async (e) => {
            e.preventDefault();
            $('mAiError').classList.add('hidden');
            const submit = $('mAiSubmitBtn');
            submit.disabled = true;
            submit.textContent = 'Designing…';
            try {
                const res = await api('/api/theme/ai', {
                    method: 'POST',
                    body: JSON.stringify({
                        prompt: $('mAiPrompt').value.trim(),
                        provider: $('mAiProvider').value,
                        apiKey: $('mAiKey').value.trim() || null,
                        imageMode: $('mAiImageMode')?.value || 'auto'
                    })
                });
                state.themeState = res;
                window.AtelierTheme?.apply(res.activeTheme, res.isDefault);
                renderAll();
                toast(`Applied '${res.activeTheme.name}'!`);
            } catch (err) {
                $('mAiError').textContent = err.message;
                $('mAiError').classList.remove('hidden');
            } finally {
                submit.disabled = false;
                submit.textContent = 'Transform UI Now';
            }
        });

        $('mAiResetBtn').addEventListener('click', async () => {
            const res = await api('/api/theme/reset', { method: 'POST' });
            state.themeState = res;
            window.AtelierTheme?.apply(res.activeTheme, res.isDefault);
            renderAll();
            toast('Reset to default theme');
        });

        $('mHistoryList').addEventListener('click', async (e) => {
            const btn = e.target.closest('[data-restore]');
            if (!btn) return;
            const res = await api(`/api/theme/restore/${btn.dataset.restore}`, { method: 'POST' });
            state.themeState = res;
            window.AtelierTheme?.apply(res.activeTheme, res.isDefault);
            renderAll();
            toast(`Restored '${res.activeTheme.name}'`);
        });

        $('mQuickTimerForm').addEventListener('submit', async (e) => {
            e.preventDefault();
            const mins = Number($('mTimerMins').value);
            try {
                await api('/api/automations', {
                    method: 'POST',
                    body: JSON.stringify({
                        name: `Mobile ${mins}m All Off`,
                        triggerType: 'Countdown',
                        delayMinutes: mins,
                        actionType: 'AllOff',
                        targetName: ''
                    })
                });
                toast(`Timer set: All Off in ${mins} min`);
                loadAll();
            } catch (err) { toast(err.message); }
        });

        // Quick Add Device Sheet
        const syncDevTypeSlider = () => {
            const t = state.types.find(x => x.typeName === $('mDevType').value);
            if (!t) return;
            const s = $('mDevVal');
            s.min = t.minValue;
            s.max = t.maxValue;
            s.value = Math.round((t.minValue + t.maxValue) / 2);
            $('mDevValLabel').textContent = `Initial ${t.settingName}: ${s.value}${t.unit} (${t.minValue}-${t.maxValue}${t.unit})`;
        };

        $('mOpenAddBtn').addEventListener('click', () => {
            $('mAddErr').classList.add('hidden');
            $('mDevName').value = '';
            $('mDevRoom').innerHTML = state.rooms.map(r => `<option value="${r.id}">${esc(r.name)}</option>`).join('');
            $('mDevType').innerHTML = state.types.map(t => `<option value="${esc(t.typeName)}">${esc(t.typeName)}</option>`).join('');
            syncDevTypeSlider();
            $('mAddSheet').classList.remove('hidden');
        });
        $('mCloseSheetBtn').addEventListener('click', () => $('mAddSheet').classList.add('hidden'));
        $('mDevType').addEventListener('change', syncDevTypeSlider);
        $('mDevVal').addEventListener('input', () => {
            const t = state.types.find(x => x.typeName === $('mDevType').value);
            if (t) $('mDevValLabel').textContent = `Initial ${t.settingName}: ${$('mDevVal').value}${t.unit}`;
        });

        $('mAddDeviceForm').addEventListener('submit', async (e) => {
            e.preventDefault();
            $('mAddErr').classList.add('hidden');
            try {
                await api('/api/devices', {
                    method: 'POST',
                    body: JSON.stringify({
                        name: $('mDevName').value.trim(),
                        deviceType: $('mDevType').value,
                        initialSetting: Number($('mDevVal').value),
                        roomId: Number($('mDevRoom').value)
                    })
                });
                $('mAddSheet').classList.add('hidden');
                toast('Device added!');
                loadAll();
            } catch (err) {
                $('mAddErr').textContent = err.message;
                $('mAddErr').classList.remove('hidden');
            }
        });
    }

    function esc(s) {
        return String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }

    bindEvents();
    loadAll();
    connectSse();
})();
