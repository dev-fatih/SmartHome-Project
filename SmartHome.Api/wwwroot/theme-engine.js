(() => {
    const LOADED_FONTS = new Set(['Plus Jakarta Sans', 'Space Grotesk']);

    function ensureFontLoaded(fontName) {
        if (!fontName || LOADED_FONTS.has(fontName)) return;
        LOADED_FONTS.add(fontName);
        const link = document.createElement('link');
        link.rel = 'stylesheet';
        link.href = `https://fonts.googleapis.com/css2?family=${encodeURIComponent(fontName)}:wght@400;500;600;700&display=swap`;
        document.head.appendChild(link);
    }

    const CUSTOM_PROPS = [
        '--bg-canvas', '--bg-card', '--bg-card-elevated', '--bg-recessed',
        '--bg-pill', '--bg-modal', '--ink-primary', '--ink-secondary',
        '--brand-primary', '--brand-primary-hover', '--brand-sage',
        '--sunbeam-1', '--sunbeam-2', '--sunbeam-3',
        '--font-display', '--font-body'
    ];

    const SCENE_SVGS = {
        'villa-nature': `
            <svg viewBox="0 0 1440 900" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg">
                <defs>
                    <linearGradient id="vnSky" x1="0" y1="0" x2="0" y2="1">
                        <stop offset="0%" stop-color="#D7EADF"/>
                        <stop offset="55%" stop-color="#F2EFE4"/>
                        <stop offset="100%" stop-color="#C8DFC5"/>
                    </linearGradient>
                    <linearGradient id="vnGlow" x1="0" y1="0" x2="0" y2="1">
                        <stop offset="0%" stop-color="#FFE09E"/>
                        <stop offset="100%" stop-color="#F5B056"/>
                    </linearGradient>
                </defs>
                <rect width="1440" height="900" fill="url(#vnSky)"/>
                <circle cx="1120" cy="180" r="88" fill="#FFF3D1" opacity="0.85"/>
                <path d="M0 560 Q260 390 540 490 T1100 440 T1440 500 L1440 900 L0 900 Z" fill="#9BBEA0" opacity="0.55"/>
                <path d="M0 640 Q340 500 720 590 T1440 560 L1440 900 L0 900 Z" fill="#6E9A77" opacity="0.65"/>
                <path d="M0 740 Q420 670 860 730 T1440 700 L1440 900 L0 900 Z" fill="#466F52" opacity="0.8"/>
                <!-- Pine Forest Silhouettes -->
                <g fill="#2F543B" opacity="0.85">
                    <polygon points="110,740 155,560 200,740"/><polygon points="180,750 235,520 290,750"/>
                    <polygon points="270,745 310,600 350,745"/><polygon points="1080,755 1135,540 1190,755"/>
                    <polygon points="1175,760 1240,510 1305,760"/><polygon points="1280,765 1335,580 1390,765"/>
                </g>
                <!-- Modern Architectural Glass Villa -->
                <g transform="translate(460, 495)">
                    <rect x="0" y="180" width="520" height="18" rx="4" fill="#3D4C41"/>
                    <rect x="30" y="68" width="460" height="114" rx="5" fill="#F4EFE6" stroke="#2D3A30" stroke-width="3"/>
                    <rect x="10" y="54" width="500" height="18" rx="3" fill="#2A342C"/>
                    <rect x="140" y="8" width="260" height="50" rx="4" fill="#EAE3D6" stroke="#2D3A30" stroke-width="3"/>
                    <rect x="122" y="0" width="296" height="12" rx="3" fill="#2A342C"/>
                    <!-- Warm Lit Panoramic Windows -->
                    <rect x="52" y="84" width="132" height="92" rx="3" fill="url(#vnGlow)" opacity="0.88"/>
                    <rect x="200" y="84" width="150" height="92" rx="3" fill="url(#vnGlow)" opacity="0.92"/>
                    <rect x="366" y="84" width="102" height="92" rx="3" fill="url(#vnGlow)" opacity="0.82"/>
                    <rect x="160" y="18" width="220" height="36" rx="2" fill="url(#vnGlow)" opacity="0.85"/>
                    <!-- Infinity Pool Reflection -->
                    <rect x="55" y="204" width="410" height="34" rx="8" fill="#6BB6C9" opacity="0.65"/>
                    <rect x="85" y="212" width="120" height="6" rx="3" fill="#FFE8B5" opacity="0.55"/>
                    <rect x="240" y="216" width="140" height="5" rx="2.5" fill="#FFE8B5" opacity="0.45"/>
                </g>
            </svg>`,
        'ocean-villa': `
            <svg viewBox="0 0 1440 900" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg">
                <defs><linearGradient id="ovSky" x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stop-color="#BCE0F4"/><stop offset="55%" stop-color="#FDEBD0"/><stop offset="100%" stop-color="#2980B9"/></linearGradient></defs>
                <rect width="1440" height="900" fill="url(#ovSky)"/>
                <circle cx="980" cy="240" r="78" fill="#FFF2CC" opacity="0.9"/>
                <rect y="520" width="1440" height="380" fill="#236E96" opacity="0.72"/>
                <path d="M0 640 Q360 610 720 640 T1440 640 L1440 900 L0 900 Z" fill="#1A5476" opacity="0.6"/>
                <g transform="translate(490, 440)">
                    <rect x="20" y="50" width="420" height="100" rx="6" fill="#FFFFFF" opacity="0.92"/>
                    <rect x="0" y="38" width="460" height="15" rx="3" fill="#1F3A52"/>
                    <rect x="45" y="68" width="170" height="76" rx="3" fill="#FFCE85" opacity="0.88"/>
                    <rect x="235" y="68" width="175" height="76" rx="3" fill="#FFCE85" opacity="0.85"/>
                </g>
            </svg>`,
        'mountain-cabin': `
            <svg viewBox="0 0 1440 900" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg">
                <rect width="1440" height="900" fill="#1D2630"/>
                <polygon points="0,700 320,240 660,700" fill="#2B3947"/>
                <polygon points="480,720 880,190 1280,720" fill="#364859"/>
                <polygon points="960,720 1240,320 1440,620 1440,720" fill="#25323F"/>
                <rect y="690" width="1440" height="210" fill="#18222B"/>
                <g transform="translate(560, 540)">
                    <polygon points="0,150 160,10 320,150" fill="#5A3D2B"/>
                    <rect x="110" y="75" width="100" height="75" rx="4" fill="#FFBE6B" opacity="0.9"/>
                </g>
            </svg>`,
        'tokyo-night': `
            <svg viewBox="0 0 1440 900" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg">
                <rect width="1440" height="900" fill="#0B0918"/>
                <circle cx="720" cy="360" r="190" fill="#FF2E88" opacity="0.22"/>
                <g fill="#17122D">
                    <rect x="80" y="420" width="120" height="480"/><rect x="240" y="310" width="150" height="590"/>
                    <rect x="440" y="380" width="110" height="520"/><rect x="620" y="250" width="190" height="650"/>
                    <rect x="860" y="340" width="140" height="560"/><rect x="1060" y="290" width="160" height="610"/>
                    <rect x="1260" y="410" width="130" height="490"/>
                </g>
                <g fill="#00F5D4" opacity="0.45">
                    <rect x="265" y="350" width="24" height="10"/><rect x="315" y="390" width="24" height="10"/>
                    <rect x="660" y="300" width="32" height="12"/><rect x="720" y="360" width="32" height="12"/>
                    <rect x="1095" y="340" width="26" height="10"/><rect x="1150" y="410" width="26" height="10"/>
                </g>
            </svg>`,
        'desert-modern': `
            <svg viewBox="0 0 1440 900" preserveAspectRatio="xMidYMid slice" xmlns="http://www.w3.org/2000/svg">
                <defs><linearGradient id="dmSky" x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stop-color="#F6D5B0"/><stop offset="60%" stop-color="#E89D6C"/><stop offset="100%" stop-color="#B55B3D"/></linearGradient></defs>
                <rect width="1440" height="900" fill="url(#dmSky)"/>
                <circle cx="1060" cy="230" r="90" fill="#FFF1D0" opacity="0.85"/>
                <path d="M0 620 Q380 510 780 610 T1440 570 L1440 900 L0 900 Z" fill="#C9734B" opacity="0.7"/>
                <path d="M0 720 Q460 660 940 730 T1440 690 L1440 900 L0 900 Z" fill="#9E4F32" opacity="0.85"/>
            </svg>`
    };

    function applyBackgroundPhoto(imageUrl) {
        const container = document.querySelector('.ambient-canvas') || document.querySelector('.m-ambient');
        if (!container) return;
        let photoEl = document.getElementById('aiPhotoBackdrop');
        if (!imageUrl) {
            if (photoEl) photoEl.remove();
            return;
        }
        if (!photoEl) {
            photoEl = document.createElement('div');
            photoEl.id = 'aiPhotoBackdrop';
            photoEl.className = 'ai-photo-backdrop';
            photoEl.innerHTML = '<img alt="" /><div class="ai-photo-scrim"></div>';
            container.prepend(photoEl);
        }
        const img = photoEl.querySelector('img');
        if (img && img.getAttribute('src') !== imageUrl) {
            img.onerror = () => {
                // Gracefully fall back to ambient gradient if remote photo fails to load
                photoEl.remove();
            };
            img.setAttribute('src', imageUrl);
        }
    }

    function applyBackgroundScene(sceneKey) {
        const container = document.querySelector('.ambient-canvas') || document.querySelector('.m-ambient');
        if (!container) return;
        let sceneEl = document.getElementById('aiSceneBackdrop');
        if (!sceneKey || sceneKey === 'none' || !SCENE_SVGS[sceneKey]) {
            if (sceneEl) sceneEl.remove();
            return;
        }
        if (!sceneEl) {
            sceneEl = document.createElement('div');
            sceneEl.id = 'aiSceneBackdrop';
            sceneEl.className = 'ai-scene-backdrop';
            container.prepend(sceneEl);
        }
        sceneEl.innerHTML = SCENE_SVGS[sceneKey];
    }

    function applyCustomCss(css) {
        let styleEl = document.getElementById('aiCustomCss');
        if (!css) {
            if (styleEl) styleEl.remove();
            return;
        }
        if (!styleEl) {
            styleEl = document.createElement('style');
            styleEl.id = 'aiCustomCss';
            document.head.appendChild(styleEl);
        }
        styleEl.textContent = css;
    }

    function applyOrderList(attrName, orderCsv) {
        if (!orderCsv) return;
        orderCsv.split(',').forEach((name, idx) => {
            const el = document.querySelector(`[${attrName}="${name.trim()}"]`);
            if (el) el.style.order = String(idx + 1);
        });
    }

    function applyClockActivitySwap(shouldSwap) {
        const heroStrip = document.querySelector('.hero-strip');
        const activityCard = document.querySelector('.hero-pulse-card');
        const energyCard = document.querySelector('.energy-card');
        const kpiCluster = document.querySelector('.kpi-cluster');
        const clockTile = document.querySelector('.kpi-clock');
        if (!heroStrip || !activityCard || !kpiCluster || !clockTile) return;

        if (shouldSwap) {
            // Put CLOCK in the big left hero slot, and HOME ACTIVITY in the small 4th KPI tile slot!
            if (clockTile.parentElement !== heroStrip) {
                heroStrip.insertBefore(clockTile, energyCard || heroStrip.firstChild);
            }
            if (activityCard.parentElement !== kpiCluster) {
                kpiCluster.appendChild(activityCard);
            }
            clockTile.classList.add('hero-clock-expanded');
            clockTile.dataset.heroItem = 'activity';
            delete clockTile.dataset.kpiItem;

            activityCard.classList.add('kpi-activity-compact');
            delete activityCard.dataset.heroItem;
            activityCard.dataset.kpiItem = 'clock';

            let dateEl = clockTile.querySelector('.hero-clock-date');
            if (!dateEl) {
                dateEl = document.createElement('span');
                dateEl.className = 'hero-clock-date';
                clockTile.appendChild(dateEl);
            }
            dateEl.textContent = new Date().toLocaleDateString(undefined, { weekday: 'long', month: 'short', day: 'numeric' });
        } else {
            // Restore original DOM locations
            if (activityCard.parentElement !== heroStrip) {
                heroStrip.insertBefore(activityCard, energyCard || heroStrip.firstChild);
            }
            if (clockTile.parentElement !== kpiCluster) {
                kpiCluster.appendChild(clockTile);
            }
            clockTile.classList.remove('hero-clock-expanded');
            delete clockTile.dataset.heroItem;
            clockTile.dataset.kpiItem = 'clock';

            activityCard.classList.remove('kpi-activity-compact');
            activityCard.dataset.heroItem = 'activity';
            delete activityCard.dataset.kpiItem;
            const dateEl = clockTile.querySelector('.hero-clock-date');
            if (dateEl) dateEl.remove();
        }
    }

    function applyTheme(theme, isDefault) {
        const root = document.documentElement;

        if (isDefault || !theme) {
            CUSTOM_PROPS.forEach(p => root.style.removeProperty(p));
            delete root.dataset.aiActive;
            delete root.dataset.cardStyle;
            delete root.dataset.radius;
            delete root.dataset.density;
            delete root.dataset.anim;
            delete root.dataset.ambient;
            delete root.dataset.navLayout;
            delete root.dataset.addPos;
            delete root.dataset.gridLayout;
            delete root.dataset.showHero;
            delete root.dataset.showScenes;
            delete root.dataset.showEnergy;
            delete root.dataset.swapClockActivity;
            applyClockActivitySwap(false);
            document.querySelectorAll('[data-section],[data-hero-item],[data-kpi-item]').forEach(el => { el.style.order = ''; });
            applyBackgroundPhoto('');
            applyBackgroundScene('none');
            applyCustomCss('');
            const saved = localStorage.getItem('atelier-theme') || 'day';
            root.setAttribute('data-theme', saved);
            document.querySelectorAll('[data-brand-title]').forEach(el => {
                el.textContent = 'Atelier Home';
            });
            return;
        }

        ensureFontLoaded(theme.fontDisplay);
        ensureFontLoaded(theme.fontBody);

        root.setAttribute('data-theme', theme.baseMode === 'dark' ? 'evening' : 'day');
        root.dataset.aiActive = '1';
        root.dataset.cardStyle = theme.cardStyle || 'ceramic';
        root.dataset.radius = theme.radiusStyle || 'balanced';
        root.dataset.density = theme.density || 'comfortable';
        root.dataset.anim = theme.animationLevel || 'lively';
        root.dataset.ambient = theme.ambientStyle || 'sunbeams';
        root.dataset.navLayout = theme.navLayout || 'top';
        root.dataset.addPos = theme.addDevicePosition || 'topbar';
        root.dataset.gridLayout = theme.gridLayout || 'auto';
        root.dataset.showHero = String(theme.showHero !== false);
        root.dataset.showScenes = String(theme.showScenes !== false);
        root.dataset.showEnergy = String(theme.showEnergy !== false);
        root.dataset.swapClockActivity = String(Boolean(theme.swapClockActivity));

        // Always clear previous inline orders before re-applying swap & order rules
        document.querySelectorAll('[data-section],[data-hero-item],[data-kpi-item],.hero-pulse-card,.kpi-clock').forEach(el => {
            el.style.order = '';
        });

        applyClockActivitySwap(Boolean(theme.swapClockActivity));
        applyOrderList('data-section', theme.sectionOrder || 'hero,scenes,filters,devices');
        applyOrderList('data-hero-item', theme.heroOrder || 'activity,energy,kpis');
        applyOrderList('data-kpi-item', theme.kpiOrder || 'devices,active,rooms,clock');
        applyBackgroundPhoto(theme.backgroundImageUrl || '');
        applyBackgroundScene(theme.backgroundImageUrl ? 'none' : (theme.backgroundScene || 'none'));
        applyCustomCss(theme.customCss || '');

        root.style.setProperty('--bg-canvas', theme.bgCanvas);
        root.style.setProperty('--bg-card', theme.bgCard);
        root.style.setProperty('--bg-card-elevated', theme.bgCard);
        root.style.setProperty('--bg-recessed', theme.bgRecessed);
        root.style.setProperty('--bg-modal', theme.bgCard);
        root.style.setProperty('--bg-pill', theme.cardStyle === 'glass'
            ? `color-mix(in srgb, ${theme.bgCard} 72%, transparent)`
            : theme.bgCard);
        root.style.setProperty('--ink-primary', theme.inkPrimary);
        root.style.setProperty('--ink-secondary', theme.inkSecondary);
        root.style.setProperty('--brand-primary', theme.brandPrimary);
        root.style.setProperty('--brand-primary-hover', theme.brandPrimary);
        root.style.setProperty('--brand-sage', theme.brandSage);
        root.style.setProperty('--sunbeam-1', theme.sunbeam1);
        root.style.setProperty('--sunbeam-2', theme.sunbeam2);
        root.style.setProperty('--sunbeam-3', theme.sunbeam3);
        root.style.setProperty('--font-display', `'${theme.fontDisplay}', 'Space Grotesk', sans-serif`);
        root.style.setProperty('--font-body', `'${theme.fontBody}', 'Plus Jakarta Sans', sans-serif`);

        document.querySelectorAll('[data-brand-title]').forEach(el => {
            el.textContent = theme.brandTitle || 'Atelier Home';
        });
    }

    function getSavedProvider() {
        return localStorage.getItem('atelier-ai-provider') || 'builtin';
    }

    function setSavedProvider(p) {
        localStorage.setItem('atelier-ai-provider', p);
    }

    function getSavedApiKey() {
        return localStorage.getItem('atelier-ai-key') || '';
    }

    function setSavedApiKey(k) {
        if (k) localStorage.setItem('atelier-ai-key', k);
        else localStorage.removeItem('atelier-ai-key');
    }

    window.AtelierTheme = {
        apply: applyTheme,
        getSavedProvider,
        setSavedProvider,
        getSavedApiKey,
        setSavedApiKey
    };
})();
