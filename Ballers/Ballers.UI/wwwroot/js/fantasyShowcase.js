// Drives the fantasy league showcase on the home page.
//
// Built the same way as the card showcase (cardShowcase.js): every move is an
// ordinary Motion animation on one shared timeline, created paused and driven
// from a frame loop that owns the clock, so playback eases in and out of a
// stop and the act buttons can jump anywhere. It plays while the pointer is
// over the section, or on a touch screen while the section is on screen.
//
// Four acts, and the end of the timeline is the empty pitch it starts from,
// so the loop has no seam:
//   0. pick: the eleven drop onto the pitch one by one, each with a price, and
//      the budget counts down to £0.5m;
//   1. captain: the others dim, the armband lands on the captain, and ×2;
//   2. matchday: points rise off every shirt, the captain's doubles, and the
//      gameweek total counts up;
//   3. table: the pitch dims, the table comes up, and your row climbs from
//      ninth to second.
//
// The stylesheet's resting state is the finished picture, for the still
// version (no Motion, or reduced motion). The timeline rewinds it.
window.fantasyShowcase = {
    _instances: {},
    _resume: {},

    DURATION: 10,
    CYCLE_MS: 30000,

    PICK: [0.03, 0.2],          // first player lands, last player lands
    PRICES_OFF: [0.235, 0.255],
    CAPTAIN: { dim: [0.275, 0.295], band: [0.305, 0.33], x2: [0.335, 0.36], undim: [0.385, 0.405] },
    POINTS: [0.45, 0.56],       // first bubble, last bubble
    DOUBLE: [0.585, 0.6],
    POINTS_OFF: [0.66, 0.68],
    TABLE_IN: [0.71, 0.75],
    CLIMB: [0.79, 0.86],
    TABLE_OUT: [0.93, 0.955],
    CLEAR: [0.96, 0.99],

    ACTS: [
        { from: 0.00, jump: 0.0 },     // Pick
        { from: 0.265, jump: 0.265 },  // Captain
        { from: 0.43, jump: 0.43 },    // Matchday
        { from: 0.70, jump: 0.70 }     // Table
    ],

    start: function (rootId, keepLayout) {
        this.stop(rootId, keepLayout);

        const root = document.getElementById(rootId);
        if (!root) return false;

        // Without Motion, or for anyone who has asked for less motion, the
        // finished picture stays as the stylesheet draws it.
        if (!window.Motion || typeof window.Motion.animate !== 'function') return false;
        const reduced = window.matchMedia
            && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
        if (reduced) return false;

        const { animate, inView } = window.Motion;
        const D = this.DURATION;
        const T = this;

        const q = sel => root.querySelector(sel);
        const qa = sel => Array.from(root.querySelectorAll(sel));

        const stage = q('.fs-stage');
        const pitchWrap = q('.fs-pitch-wrap');
        const players = qa('.fs-player');
        if (!stage || !pitchWrap || !players.length) return false;

        const touch = window.matchMedia('(hover: none)').matches;
        root.classList.add('is-live');
        root.classList.toggle('is-touch', touch);
        void root.offsetHeight;

        const narrow = window.matchMedia('(max-width: 640px)').matches;
        const clamp01 = v => Math.max(0, Math.min(1, v));
        const ease = k => 1 - Math.pow(1 - k, 3);

        const controls = [];
        const add = c => { if (c) { controls.push(c); } return c; };
        // Same duration and no repeat for every animation; fractions of the
        // timeline in `times`. This build of Motion takes `times` and `ease`.
        // A single easing name is given to every step: passed on its own, it
        // is applied to the whole timeline instead and skews every time in it.
        const tl = (el, props, times, easing) => el && add(animate(el, props, {
            duration: D,
            times,
            ease: Array.isArray(easing) && typeof easing[0] !== 'number'
                ? easing
                : Array(times.length - 1).fill(easing || 'linear')
        }));

        const outEase = [0.22, 1, 0.36, 1];
        const dropEase = [0.34, 1.5, 0.64, 1];   // overshoots and settles

        // Measured flat, before anything is moved to its starting pose.
        const captainEl = q('.fs-player.is-captain .fs-shirt');
        let captainAt = null;
        if (captainEl) {
            const sb = stage.getBoundingClientRect();
            const cb = captainEl.getBoundingClientRect();
            captainAt = { x: cb.left + cb.width / 2 - sb.left, y: cb.top + cb.height / 2 - sb.top };
        }

        // ── The eleven ───────────────────────────────────────────────────
        // In markup order, which is the order they are picked in.
        const [p0, p1] = T.PICK;
        const pickStep = (p1 - p0) / Math.max(1, players.length - 1);
        const landAt = players.map((_, i) => p0 + i * pickStep);
        const C = T.CAPTAIN;
        const [c0, c1] = T.CLEAR;

        players.forEach((el, i) => {
            const a = landAt[i];
            const isCaptain = el.classList.contains('is-captain');
            // Dropped in from above, then held. While the captain is chosen
            // the others dim and the captain steps forward.
            const times = [0, a - 0.012, a + 0.02, C.dim[0], C.dim[1], C.undim[0], C.undim[1], c0, c1, 1];
            tl(el, {
                opacity: [0, 0, 1, 1, isCaptain ? 1 : 0.4, isCaptain ? 1 : 0.4, 1, 1, 0, 0],
                y: [-46, -46, 0, 0, 0, 0, 0, 0, 10, -46],
                scale: [0.6, 0.6, 1, 1, isCaptain ? 1.18 : 0.94, isCaptain ? 1.18 : 0.94, 1, 1, 0.9, 0.6]
            }, times, ['linear', dropEase, 'linear', 'easeOut', 'linear', 'easeInOut', 'linear', 'easeIn', 'linear']);

            // The price shows as the player lands, until the squad is done.
            const [pr0, pr1] = T.PRICES_OFF;
            tl(el.querySelector('.fs-price'), { opacity: [0, 0, 1, 1, 0, 0] },
                [0, a, a + 0.015, pr0, pr1, 1], ['linear', 'easeOut', 'linear', 'easeIn', 'linear']);
        });

        // ── Captain ──────────────────────────────────────────────────────
        tl(q('.fs-armband'), {
            opacity: [0, 0, 1, 1, 0, 0],
            scale: [2.4, 2.4, 1, 1, 1, 2.4],
            rotate: [-200, -200, 0, 0, 0, -200]
        }, [0, C.band[0], C.band[1], c0, c1, 1], ['linear', outEase, 'linear', 'easeIn', 'linear']);

        tl(q('.fs-x2'), {
            opacity: [0, 0, 1, 1, 0, 0],
            y: [8, 8, 0, -4, -12, -12],
            scale: [0.6, 0.6, 1.2, 1, 0.9, 0.9]
        }, [0, C.x2[0], C.x2[1], C.undim[0], C.undim[1], 1], ['linear', outEase, 'linear', 'easeIn', 'linear']);

        // ── Matchday ─────────────────────────────────────────────────────
        // A bubble rises off each shirt in pick order; each one adds its points
        // to the total as it lands (in the frame loop, below). The captain's
        // bubble then swaps to the doubled number.
        const [b0, b1] = T.POINTS;
        const [d0, d1] = T.DOUBLE;
        const [po0, po1] = T.POINTS_OFF;
        const bubbleStep = (b1 - b0) / Math.max(1, players.length - 1);
        const awards = [];
        players.forEach((el, i) => {
            const bubble = el.querySelector('.fs-bubble');
            if (!bubble) return;
            const a = b0 + i * bubbleStep;
            tl(bubble, {
                opacity: [0, 0, 1, 1, 0, 0],
                y: [10, 10, -4, -4, -14, -14],
                scale: [0.5, 0.5, 1.1, 1, 0.9, 0.9]
            }, [0, a, a + 0.015, po0, po1, 1], ['linear', outEase, 'linear', 'easeIn', 'linear']);

            const base = bubble.querySelector('.fs-bubble-base');
            const doubled = bubble.querySelector('.fs-bubble-double');
            if (base && doubled) {
                tl(base, { opacity: [1, 1, 0, 0] }, [0, d0, d1, 1]);
                tl(doubled, { opacity: [0, 0, 1, 1] }, [0, d0, d1, 1]);
                const pts = parseInt(base.textContent.replace(/[^\d]/g, ''), 10) || 0;
                awards.push({ at: a, points: pts });
                awards.push({ at: d0, points: pts });   // the captain's second helping
            } else {
                const pts = parseInt(bubble.textContent.replace(/[^\d-]/g, ''), 10) || 0;
                awards.push({ at: a, points: pts });
            }
        });
        const totalPoints = awards.reduce((s, a) => s + a.points, 0);

        // Sparks round the captain as the points double.
        const sparks = q('.fs-sparks');
        if (sparks && captainAt) {
            sparks.innerHTML = '';
            sparks.style.left = captainAt.x + 'px';
            sparks.style.top = captainAt.y + 'px';
            let seed = 5;
            const rand = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647; };
            const n = narrow ? 10 : 16;
            for (let i = 0; i < n; i++) {
                const s = document.createElement('span');
                s.className = 'fs-spark';
                sparks.appendChild(s);
                const ang = (i / n) * Math.PI * 2 + rand() * 0.5;
                const dist = (narrow ? 40 : 60) + rand() * 50;
                const dx = Math.cos(ang) * dist, dy = Math.sin(ang) * dist;
                tl(s, {
                    opacity: [0, 0, 1, 0, 0],
                    x: [0, 0, dx * 0.55, dx, dx],
                    y: [0, 0, dy * 0.55, dy + 20, dy + 20],
                    scale: [0.4, 0.4, 1.3, 0.3, 0.3]
                }, [0, d0, d0 + 0.008, d0 + 0.045, 1], ['linear', 'easeOut', 'easeIn', 'linear']);
            }
        }

        // ── The table ────────────────────────────────────────────────────
        const [ti0, ti1] = T.TABLE_IN;
        const [cl0, cl1] = T.CLIMB;
        const [to0, to1] = T.TABLE_OUT;
        tl(pitchWrap, {
            opacity: [1, 1, 0.18, 0.18, 1, 1],
            scale: [1, 1, 0.95, 0.95, 1, 1]
        }, [0, ti0, ti1, to0, to1, 1], ['linear', outEase, 'linear', 'easeInOut', 'linear']);

        tl(q('.fs-table'), {
            opacity: [0, 0, 1, 1, 0, 0],
            y: [40, 40, 0, 0, -20, 40]
        }, [0, ti0, ti1, to0, to1, 1], ['linear', outEase, 'linear', 'easeIn', 'linear']);

        tl(q('.fs-climb'), { opacity: [0, 0, 1, 1, 0, 0], scale: [0.6, 0.6, 1.15, 1, 1, 0.6] },
            [0, cl1, cl1 + 0.015, to0, to1, 1], ['linear', outEase, 'linear', 'easeIn', 'linear']);

        // Rows move between slots; the table is hidden by the time they reset.
        const rowH = (q('.fs-ranks li') || {}).offsetHeight || 34;
        let youPoints = null;
        qa('.fs-row').forEach(row => {
            const from = parseInt(row.dataset.from, 10) * rowH;
            const to = parseInt(row.dataset.to, 10) * rowH;
            const isYou = row.classList.contains('is-you');
            tl(row, {
                y: [from, from, to, to, from, from],
                scale: isYou ? [1, 1, 1.04, 1, 1, 1] : [1, 1, 1, 1, 1, 1]
            }, [0, cl0, cl1, to1, to1 + 0.005, 1], ['linear', [0.65, 0, 0.35, 1], 'linear', 'linear', 'linear']);
            if (isYou) {
                const pts = row.querySelector('.fs-row-points');
                if (pts) youPoints = { el: pts, from: parseInt(pts.dataset.from, 10), to: parseInt(pts.dataset.to, 10), shown: null };
            }
        });

        // ── Captions ─────────────────────────────────────────────────────
        const captions = qa('.fs-caption');
        captions.forEach((cap, i) => {
            const a = T.ACTS[i].from;
            const b = i + 1 < T.ACTS.length ? T.ACTS[i + 1].from : c1;
            const times = i === 0
                ? [0, 0.015, b - 0.015, b, 1]
                : [0, a, a + 0.015, b - 0.015, b, 1];
            const opacity = i === 0 ? [0, 1, 1, 0, 0] : [0, 0, 1, 1, 0, 0];
            tl(cap, { opacity }, times, 'easeInOut');
        });

        controls.forEach(c => { try { c.pause(); c.time = 0; } catch { /* nothing to pause */ } });

        // ── The running numbers ──────────────────────────────────────────
        // Worked out from the timeline position, so scrubbing backwards (an
        // act button) shows the right values too.
        const budgetEl = q('.fs-hud-budget');
        const pointsEl = q('.fs-hud-points');
        const rankEl = q('.fs-hud-rank');
        const prices = players.map(el => {
            const t = (el.querySelector('.fs-price') || {}).textContent || '';
            return parseFloat(t.replace(/[^\d.]/g, '')) || 0;
        });
        const spent = prices.reduce((s, v) => s + v, 0);
        const ordinal = n => n + (n === 1 ? 'st' : n === 2 ? 'nd' : n === 3 ? 'rd' : 'th');
        const youRow = q('.fs-row.is-you');
        const rankFrom = youRow ? parseInt(youRow.dataset.from, 10) + 1 : 9;
        const rankTo = youRow ? parseInt(youRow.dataset.to, 10) + 1 : 2;
        const clearK = p => clamp01((p - c0) / (c1 - c0));   // 0 until the clear, then 1

        const budgetAt = p => {
            let s = 0;
            landAt.forEach((a, i) => { s += prices[i] * ease(clamp01((p - a) / 0.02)); });
            return 100 - s * (1 - clearK(p));
        };
        const pointsAt = p => {
            let s = 0;
            awards.forEach(a => { s += a.points * ease(clamp01((p - a.at) / 0.015)); });
            return Math.round(s * (1 - clearK(p)));
        };
        const climbK = p => p >= to1 ? 0 : ease(clamp01((p - cl0) / (cl1 - cl0)));
        const rankAt = p => p >= c0 ? rankFrom : Math.round(rankFrom + (rankTo - rankFrom) * climbK(p));

        let shown = { budget: null, points: null, rank: null };
        const paintNumbers = p => {
            const b = '£' + Math.max(0, budgetAt(p)).toFixed(1) + 'm';
            if (b !== shown.budget && budgetEl) { budgetEl.textContent = b; shown.budget = b; }
            const pts = String(pointsAt(p));
            if (pts !== shown.points && pointsEl) { pointsEl.textContent = pts; shown.points = pts; }
            const r = p < landAt[0] ? '–' : ordinal(rankAt(p));
            if (r !== shown.rank && rankEl) { rankEl.textContent = r; shown.rank = r; }
            if (youPoints) {
                const v = String(Math.round(youPoints.from + (youPoints.to - youPoints.from) * climbK(p)));
                if (v !== youPoints.shown) { youPoints.el.textContent = v; youPoints.shown = v; }
            }
        };

        // ── Playback ─────────────────────────────────────────────────────
        let progress = T._resume[rootId] || 0;
        delete T._resume[rootId];
        let shownProgress = -1;

        const seek = p => {
            const t = p * D;
            for (const c of controls) {
                try { c.time = t; } catch { /* finished or cancelled */ }
            }
        };

        let hovered = false, focused = false, onScreen = false;
        const wantsToPlay = () => touch ? onScreen : (hovered || focused);
        const syncPlaying = () => root.classList.toggle('is-playing', wantsToPlay());
        const onEnter = () => { hovered = true; syncPlaying(); };
        const onExit = () => { hovered = false; syncPlaying(); };
        const onFocusIn = () => { focused = true; syncPlaying(); };
        const onFocusOut = e => { if (!root.contains(e.relatedTarget)) { focused = false; syncPlaying(); } };
        root.addEventListener('pointerenter', onEnter);
        root.addEventListener('pointerleave', onExit);
        root.addEventListener('focusin', onFocusIn);
        root.addEventListener('focusout', onFocusOut);

        const actButtons = qa('.fs-act');
        const onActClick = e => {
            const act = T.ACTS[parseInt(e.currentTarget.dataset.act, 10)];
            if (!act) return;
            progress = act.jump;
            shownProgress = -1;
        };
        actButtons.forEach(b => b.addEventListener('click', onActClick));
        let currentAct = -1;

        // ── Dust ─────────────────────────────────────────────────────────
        const canvas = q('.fs-dust');
        const ctx = canvas && canvas.getContext ? canvas.getContext('2d') : null;
        let motes = [];
        const sizeCanvas = () => {
            if (!canvas || !ctx) return;
            const dpr = Math.min(1.5, window.devicePixelRatio || 1);
            canvas.width = Math.round(canvas.clientWidth * dpr);
            canvas.height = Math.round(canvas.clientHeight * dpr);
            ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
            let seed = 23;
            const rand = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647; };
            motes = Array.from({ length: narrow ? 16 : 36 }, () => ({
                x: rand() * canvas.clientWidth,
                y: rand() * canvas.clientHeight,
                r: 0.6 + rand() * 1.4,
                vy: 0.08 + rand() * 0.2,
                phase: rand() * Math.PI * 2,
                a: 0.15 + rand() * 0.4
            }));
        };
        sizeCanvas();
        const drawDust = t => {
            if (!ctx) return;
            const w = canvas.clientWidth, h = canvas.clientHeight;
            ctx.clearRect(0, 0, w, h);
            for (const m of motes) {
                m.y -= m.vy;
                if (m.y < -4) m.y = h + 4;
                const x = m.x + Math.sin(t * 0.0004 + m.phase) * 14;
                ctx.globalAlpha = m.a * (0.6 + 0.4 * Math.sin(t * 0.002 + m.phase));
                ctx.fillStyle = '#FFF2C8';
                ctx.beginPath();
                ctx.arc(x, m.y, m.r, 0, Math.PI * 2);
                ctx.fill();
            }
            ctx.globalAlpha = 1;
        };

        // ── The frame loop ───────────────────────────────────────────────
        const SPEED_EASE = 0.06;
        let speed = 0, last = 0, frame = 0;

        const tick = now => {
            frame = requestAnimationFrame(tick);

            const dt = last ? Math.min(64, now - last) : 16;
            last = now;
            speed += ((wantsToPlay() ? 1 : 0) - speed) * SPEED_EASE;
            if (speed < 0.001) speed = 0;
            progress += speed * dt / T.CYCLE_MS;
            if (progress >= 1) progress -= 1;

            if (Math.abs(progress - shownProgress) > 0.00005) {
                seek(progress);
                shownProgress = progress;
                paintNumbers(progress);

                let act = 0;
                T.ACTS.forEach((a, i) => { if (progress >= a.from - 0.001) act = i; });
                if (act !== currentAct) {
                    actButtons.forEach((b, i) => {
                        b.classList.toggle('is-current', i === act);
                        if (i === act) b.setAttribute('aria-current', 'step');
                        else b.removeAttribute('aria-current');
                    });
                    currentAct = act;
                }
            }

            drawDust(now);
        };

        const startLoop = () => { if (!frame) { last = 0; frame = requestAnimationFrame(tick); } };
        const stopLoop = () => { if (frame) cancelAnimationFrame(frame); frame = 0; };

        seek(progress);
        paintNumbers(progress);

        // Rebuilt on a real change of width, since the sparks and table rows
        // are placed from measurements.
        let resizeTimer = 0;
        const startWidth = stage.clientWidth;
        const onResize = () => {
            clearTimeout(resizeTimer);
            resizeTimer = setTimeout(() => {
                if (Math.abs(stage.clientWidth - startWidth) <= 30) { sizeCanvas(); return; }
                T._resume[rootId] = progress;
                T.start(rootId, true);
            }, 250);
        };
        window.addEventListener('resize', onResize);

        let stopWatching = null, stopWatchingPlay = null;
        if (typeof inView === 'function') {
            stopWatching = inView(root, () => {
                startLoop();
                return () => stopLoop();
            }, { amount: 0 });
            if (touch) {
                stopWatchingPlay = inView(stage, () => {
                    onScreen = true; syncPlaying();
                    return () => { onScreen = false; syncPlaying(); };
                }, { amount: 0.5 });
            }
        } else {
            onScreen = true;
            syncPlaying();
            startLoop();
        }

        this._instances[rootId] = {
            controls,
            teardown: keep => {
                stopLoop();
                clearTimeout(resizeTimer);
                window.removeEventListener('resize', onResize);
                actButtons.forEach(b => b.removeEventListener('click', onActClick));
                root.removeEventListener('pointerenter', onEnter);
                root.removeEventListener('pointerleave', onExit);
                root.removeEventListener('focusin', onFocusIn);
                root.removeEventListener('focusout', onFocusOut);
                if (typeof stopWatching === 'function') stopWatching();
                if (typeof stopWatchingPlay === 'function') stopWatchingPlay();
                if (sparks) sparks.innerHTML = '';
                if (!keep) root.classList.remove('is-live', 'is-touch', 'is-playing');
            }
        };

        return true;
    },

    stop: function (rootId, keepLayout) {
        const instance = this._instances[rootId];
        if (!instance) return;

        for (const c of instance.controls) {
            try { c.cancel(); } catch { /* nothing to cancel */ }
        }
        instance.teardown(!!keepLayout);
        delete this._instances[rootId];
    }
};
