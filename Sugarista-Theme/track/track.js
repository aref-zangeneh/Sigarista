(function () {
  const API_BASE = (window.SUGARISTA_API_BASE_URL || '/api').replace(/\/+$/, '');
  const RECENT_KEY = 'sugarista_recent_orders';

  const els = {
    cafeName: document.getElementById('trk-cafe-name'),
    themeBtn: document.getElementById('trk-theme-btn'),
    themeIcon: document.getElementById('trk-theme-icon'),
    form: document.getElementById('trk-search-form'),
    input: document.getElementById('trk-code-input'),
    recentWrap: document.getElementById('trk-recent-wrap'),
    recentPills: document.getElementById('trk-recent-pills'),
    loading: document.getElementById('trk-loading'),
    error: document.getElementById('trk-error'),
    errorText: document.getElementById('trk-error-text'),
    empty: document.getElementById('trk-empty'),
    result: document.getElementById('trk-result'),
    greeting: document.getElementById('trk-greeting'),
    codeDisplay: document.getElementById('trk-code-display'),
    copyCode: document.getElementById('trk-copy-code'),
    shareBtn: document.getElementById('trk-share-btn'),
    liveBadge: document.getElementById('trk-live-badge'),
    liveLabel: document.getElementById('trk-live-label'),
    statusBanner: document.getElementById('trk-status-banner'),
    statusTitle: document.getElementById('trk-status-title'),
    statusSub: document.getElementById('trk-status-sub'),
    etaPill: document.getElementById('trk-eta-pill'),
    progressWrap: document.getElementById('trk-progress-wrap'),
    progressFill: document.getElementById('trk-progress-fill'),
    stepsList: document.getElementById('trk-steps'),
    serviceType: document.getElementById('trk-service-type'),
    createdAt: document.getElementById('trk-created-at'),
    paymentStatus: document.getElementById('trk-payment-status'),
    itemsCount: document.getElementById('trk-items-count'),
    linesList: document.getElementById('trk-lines-list'),
    totals: document.getElementById('trk-totals'),
    callBtn: document.getElementById('trk-call-btn'),
    cancelBtn: document.getElementById('trk-cancel-btn'),
    policyNote: document.getElementById('trk-policy-note'),
    toast: document.getElementById('trk-toast'),
  };

  let currentOrder = null;
  let eventSource = null;
  let pollTimer = null;
  let etaTimer = null;
  let lastFulfillmentStatus = null;

  const FA_DIGITS = '۰۱۲۳۴۵۶۷۸۹';
  function toFa(val) {
    return String(val ?? '').replace(/\d/g, (d) => FA_DIGITS[Number(d)]);
  }
  function toEnDigits(raw) {
    return String(raw ?? '')
      .replace(/[۰-۹]/g, (c) => String(c.charCodeAt(0) - 0x06f0))
      .replace(/[٠-٩]/g, (c) => String(c.charCodeAt(0) - 0x0660))
      .replace(/^#+/, '')
      .trim();
  }
  function formatToman(n) {
    const rounded = Math.round(Number(n) || 0);
    return `${toFa(rounded.toLocaleString('en-US'))} تومان`;
  }
  function formatTime(iso) {
    if (!iso) return '';
    try {
      return new Intl.DateTimeFormat('fa-IR', {
        timeZone: 'Asia/Tehran',
        hour: '2-digit',
        minute: '2-digit',
      }).format(new Date(iso));
    } catch {
      return '';
    }
  }
  function formatDateTime(iso) {
    if (!iso) return '—';
    try {
      return new Intl.DateTimeFormat('fa-IR', {
        timeZone: 'Asia/Tehran',
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
      }).format(new Date(iso));
    } catch {
      return '—';
    }
  }

  let toastTimeout = null;
  function showToast(msg) {
    els.toast.textContent = msg;
    els.toast.hidden = false;
    clearTimeout(toastTimeout);
    toastTimeout = setTimeout(() => {
      els.toast.hidden = true;
    }, 2400);
  }

  function playReadyChime() {
    try {
      if (navigator.vibrate) navigator.vibrate([120, 60, 140]);
      const Ctx = window.AudioContext || window.webkitAudioContext;
      if (!Ctx) return;
      const ctx = new Ctx();
      const now = ctx.currentTime;
      [523.25, 659.25, 783.99].forEach((freq, idx) => {
        const osc = ctx.createOscillator();
        const gain = ctx.createGain();
        osc.type = 'sine';
        osc.frequency.setValueAtTime(freq, now + idx * 0.12);
        gain.gain.setValueAtTime(0.0001, now + idx * 0.12);
        gain.gain.exponentialRampToValueAtTime(0.08, now + idx * 0.12 + 0.02);
        gain.gain.exponentialRampToValueAtTime(0.0001, now + idx * 0.12 + 0.28);
        osc.connect(gain);
        gain.connect(ctx.destination);
        osc.start(now + idx * 0.12);
        osc.stop(now + idx * 0.12 + 0.3);
      });
      setTimeout(() => ctx.close().catch(() => {}), 900);
    } catch {}
  }

  // Theme toggle
  function renderThemeIcon() {
    const isDark = document.documentElement.dataset.theme === 'dark';
    els.themeIcon.innerHTML = isDark
      ? '<circle cx="12" cy="12" r="4.2"/><path d="M12 2.5v2M12 19.5v2M2.5 12h2M19.5 12h2M5.2 5.2l1.4 1.4M17.4 17.4l1.4 1.4M18.8 5.2l-1.4 1.4M6.6 17.4l-1.4 1.4"/>'
      : '<path d="M21 12.79A9 9 0 1 1 11.21 3a7 7 0 0 0 9.79 9.79Z"/>';
  }
  renderThemeIcon();
  els.themeBtn.addEventListener('click', () => {
    const next = document.documentElement.dataset.theme === 'dark' ? 'light' : 'dark';
    document.documentElement.dataset.theme = next;
    try {
      localStorage.setItem('sugarista_theme_pref', JSON.stringify({ mode: 'manual', value: next }));
    } catch {}
    renderThemeIcon();
  });

  // Recent orders memory
  function getRecentCodes() {
    try {
      const parsed = JSON.parse(localStorage.getItem(RECENT_KEY) || '[]');
      return Array.isArray(parsed) ? parsed.slice(0, 5) : [];
    } catch {
      return [];
    }
  }
  function rememberCode(code) {
    if (!code) return;
    const list = [code, ...getRecentCodes().filter((c) => c !== code)].slice(0, 5);
    try {
      localStorage.setItem(RECENT_KEY, JSON.stringify(list));
    } catch {}
    renderRecentPills();
  }
  function renderRecentPills() {
    const list = getRecentCodes();
    if (!list.length) {
      els.recentWrap.hidden = true;
      return;
    }
    els.recentWrap.hidden = false;
    els.recentPills.innerHTML = '';
    list.forEach((code) => {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'trk-recent-pill';
      btn.textContent = code;
      btn.addEventListener('click', () => startTracking(code));
      els.recentPills.appendChild(btn);
    });
  }
  renderRecentPills();

  function stopLiveUpdates() {
    if (eventSource) {
      eventSource.close();
      eventSource = null;
    }
    if (pollTimer) {
      clearInterval(pollTimer);
      pollTimer = null;
    }
    if (etaTimer) {
      clearInterval(etaTimer);
      etaTimer = null;
    }
  }

  function resolveStepIndex(order) {
    if (order.status === 'Cancelled' || order.status === 'Failed' || order.status === 'PendingPayment') {
      return -1;
    }
    switch (order.fulfillmentStatus) {
      case 'Completed': return 3;
      case 'Ready': return 2;
      case 'Preparing': return 1;
      case 'Registered':
      default: return 0;
    }
  }

  function updateEta(order) {
    if (!order || order.status !== 'Paid' && order.status !== 'PartiallyPaid') {
      els.etaPill.hidden = true;
      return;
    }
    if (order.fulfillmentStatus === 'Ready') {
      els.etaPill.textContent = '✨ آماده تحویل در پیشخوان';
      els.etaPill.hidden = false;
      return;
    }
    if (order.fulfillmentStatus === 'Completed') {
      els.etaPill.hidden = true;
      return;
    }
    if (order.estimatedReadyAt) {
      const diffMin = Math.ceil((new Date(order.estimatedReadyAt).getTime() - Date.now()) / 60000);
      if (diffMin > 1) {
        els.etaPill.textContent = `⏱ حدود ${toFa(diffMin)} دقیقه دیگر`;
        els.etaPill.hidden = false;
        return;
      }
      if (diffMin >= -2) {
        els.etaPill.textContent = '⏱ لحظاتی دیگر آماده می‌شود';
        els.etaPill.hidden = false;
        return;
      }
    }
    els.etaPill.hidden = true;
  }

  const STEP_ICONS = {
    check: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M20 6 9 17l-5-5"/></svg>',
    brew: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17 8h1a4 4 0 0 1 0 8h-1"/><path d="M3 8h14v9a4 4 0 0 1-4 4H7a4 4 0 0 1-4-4Z"/><line x1="6" y1="2" x2="6" y2="4"/><line x1="10" y1="2" x2="10" y2="4"/><line x1="14" y1="2" x2="14" y2="4"/></svg>',
    package: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16Z"/><path d="m3.3 7 8.7 5 8.7-5"/><path d="M12 22V12"/></svg>',
    scooter: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="5.5" cy="17.5" r="2.5"/><circle cx="18.5" cy="17.5" r="2.5"/><path d="M8 17.5h7l2.5-6.5h-4l-1-3H9"/><path d="M15 6h3l1.5 5"/></svg>',
    bell: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M18 8a6 6 0 0 0-12 0c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 0 1-3.46 0"/></svg>',
    card: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="5" width="20" height="14" rx="2"/><line x1="2" y1="10" x2="22" y2="10"/></svg>',
    star: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 2l2.4 5.2L20 8l-4 3.9.9 5.6L12 14.8 7.1 17.5 8 11.9 4 8l5.6-.8Z"/></svg>',
  };

  function renderOrder(order) {
    const prevStage = lastFulfillmentStatus;
    lastFulfillmentStatus = order.fulfillmentStatus;
    if (prevStage && prevStage !== order.fulfillmentStatus) {
      if (order.fulfillmentStatus === 'Ready') {
        playReadyChime();
        showToast(order.trackingFlow === 'Delivery' ? 'سفارش شما آماده ارسال است!' : 'سفارش شما آماده تحویل است!');
      } else if (order.fulfillmentStatus === 'OutForDelivery') {
        playReadyChime();
        showToast('سفارش شما تحویل پیک شد و در راه است!');
      }
    }

    currentOrder = order;
    rememberCode(order.trackingCode);

    els.loading.hidden = true;
    els.error.hidden = true;
    els.empty.hidden = true;
    els.result.hidden = false;

    if (order.cafeName) els.cafeName.textContent = order.cafeName;
    els.greeting.textContent = order.customerFirstName
      ? `سفارش شما، ${order.customerFirstName} عزیز`
      : 'جزئیات و وضعیت زنده سفارش شما';
    els.codeDisplay.textContent = `#${order.trackingCode}`;

    // Status banner
    const isTerminal = order.fulfillmentStatus === 'Completed' || order.status === 'Cancelled' || order.status === 'Failed';
    els.liveBadge.classList.toggle('is-done', isTerminal);
    els.liveLabel.textContent = isTerminal ? 'وضعیت نهایی' : 'بروزرسانی زنده';

    els.statusBanner.className = 'trk-status-banner';
    if (order.fulfillmentStatus === 'Ready' || order.fulfillmentStatus === 'OutForDelivery' || order.fulfillmentStatus === 'Completed') {
      els.statusBanner.classList.add('is-ready');
    } else if (order.status === 'Cancelled' || order.status === 'Failed') {
      els.statusBanner.classList.add('is-bad');
    } else if (order.status === 'PendingPayment') {
      els.statusBanner.classList.add('is-warn');
    }

    els.statusTitle.textContent = order.fulfillmentStatusLabel || 'در حال بررسی';
    els.statusSub.textContent = order.statusDescription || 'وضعیت سفارش شما به‌صورت زنده بروزرسانی می‌شود.';

    updateEta(order);

    // Dynamic flow-aware progress stepper (4 or 5 stages depending on Delivery / DineIn / TakeAway / Pickup)
    const steps = Array.isArray(order.trackingSteps) ? order.trackingSteps : [];
    if (steps.length === 0) {
      els.progressWrap.hidden = true;
    } else {
      els.progressWrap.hidden = false;
      els.stepsList.style.setProperty('--step-count', String(steps.length));

      let activeOrDoneCount = 0;
      let currentIdx = -1;
      steps.forEach((s, idx) => {
        if (s.state === 'done') activeOrDoneCount = idx;
        if (s.state === 'current') currentIdx = idx;
      });
      const progressIdx = currentIdx >= 0 ? currentIdx : activeOrDoneCount;
      const pct = steps.length <= 1
        ? 100
        : progressIdx === 0
          ? 6
          : Math.round((progressIdx / (steps.length - 1)) * 100);
      els.progressFill.style.width = `${Math.min(100, Math.max(6, pct))}%`;

      els.stepsList.innerHTML = steps.map((step) => `
        <li class="trk-step ${step.state === 'done' ? 'is-done' : step.state === 'current' ? 'is-current' : ''}">
          <span class="trk-step-dot">${STEP_ICONS[step.icon] || STEP_ICONS.check}</span>
          <span class="trk-step-label">${escapeHtml(step.label)}</span>
          <small class="trk-step-time">${formatTime(step.timestamp)}</small>
        </li>
      `).join('');
    }

    // Meta strip
    els.serviceType.textContent = order.serviceTypeLabel || 'تحویل در کافه';
    els.createdAt.textContent = formatDateTime(order.createdAt);
    const payLabels = {
      Paid: order.paymentMethodLabel ? `پرداخت‌شده (${order.paymentMethodLabel})` : 'پرداخت‌شده ✓',
      PartiallyPaid: 'پرداخت بخشی',
      PendingPayment: order.paymentMethodLabel ? `در انتظار (${order.paymentMethodLabel})` : 'در انتظار پرداخت',
      Cancelled: 'لغو شده',
      Failed: 'ناموفق',
    };
    els.paymentStatus.textContent = payLabels[order.status] || order.status;

    // Lines
    const lines = Array.isArray(order.lines) ? order.lines : [];
    const totalQty = lines.reduce((sum, l) => sum + (Number(l.quantity) || 0), 0);
    els.itemsCount.textContent = `${toFa(totalQty)} قلم`;
    els.linesList.innerHTML = '';
    lines.forEach((line) => {
      const li = document.createElement('li');
      li.className = 'trk-line-row';
      const extras = [
        line.sizeLabel,
        ...(line.optionLabels || []),
        ...(line.modifierLabels || []),
      ].filter(Boolean);
      li.innerHTML = `
        <div class="trk-line-info">
          <span class="trk-line-title">${toFa(line.quantity)} × ${escapeHtml(line.persianName)}</span>
          ${extras.length ? `<span class="trk-line-sub">${escapeHtml(extras.join(' · '))}</span>` : ''}
        </div>
        <span class="trk-line-price">${formatToman(line.lineTotal)}</span>
      `;
      els.linesList.appendChild(li);
    });

    // Financial breakdown (clean customer-facing packaging total only)
    const rows = [];
    if (Number(order.packagingFee) > 0) {
      rows.push(`<div class="trk-total-row"><span>هزینه بسته‌بندی</span><span>${formatToman(order.packagingFee)}</span></div>`);
    }
    if (Number(order.deliveryFee) > 0) {
      rows.push(`<div class="trk-total-row"><span>هزینه ارسال</span><span>${formatToman(order.deliveryFee)}</span></div>`);
    }
    if (Number(order.discountTotal) > 0) {
      rows.push(`<div class="trk-total-row"><span>تخفیف</span><span>− ${formatToman(order.discountTotal)}</span></div>`);
    }
    rows.push(`<div class="trk-total-row is-grand"><span>مبلغ کل سفارش</span><span>${formatToman(order.totalAmount)}</span></div>`);
    if (Number(order.amountPaid) > 0 && Math.abs(order.amountPaid - order.totalAmount) > 1) {
      rows.push(`<div class="trk-total-row"><span>پرداخت‌شده</span><span>${formatToman(order.amountPaid)}</span></div>`);
    }
    els.totals.innerHTML = rows.join('');

    // Contact & Cancel actions
    if (order.contactPhone) {
      els.callBtn.href = `tel:${order.contactPhone}`;
      els.callBtn.hidden = false;
    } else {
      els.callBtn.hidden = true;
    }
    els.cancelBtn.hidden = !order.canCancel;

    if (order.refundPolicyNote && order.canCancel) {
      els.policyNote.textContent = order.refundPolicyNote;
      els.policyNote.hidden = false;
    } else {
      els.policyNote.hidden = true;
    }
  }

  function escapeHtml(str) {
    return String(str ?? '')
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;');
  }

  async function fetchOnce(code) {
    const res = await fetch(`${API_BASE}/orders/status/${encodeURIComponent(code)}`, { cache: 'no-store' });
    if (res.status === 404) {
      throw new Error('سفارشی با این کد پیگیری یافت نشد. لطفاً کد را دوباره بررسی کنید.');
    }
    if (!res.ok) {
      throw new Error('خطا در دریافت اطلاعات سفارش. لطفاً لحظاتی دیگر تلاش کنید.');
    }
    return res.json();
  }

  function startLiveStream(code) {
    stopLiveUpdates();
    etaTimer = setInterval(() => {
      if (currentOrder) updateEta(currentOrder);
    }, 30000);

    const startPollingFallback = () => {
      if (pollTimer) return;
      pollTimer = setInterval(async () => {
        try {
          const updated = await fetchOnce(code);
          renderOrder(updated);
          if (updated.fulfillmentStatus === 'Completed' || updated.status === 'Cancelled' || updated.status === 'Failed') {
            stopLiveUpdates();
          }
        } catch {}
      }, 8000);
    };

    if (typeof EventSource === 'undefined') {
      startPollingFallback();
      return;
    }

    try {
      const es = new EventSource(`${API_BASE}/orders/status/${encodeURIComponent(code)}/stream`);
      eventSource = es;
      es.addEventListener('order_status', (evt) => {
        try {
          const data = JSON.parse(evt.data);
          renderOrder(data);
          if (data.fulfillmentStatus === 'Completed' || data.status === 'Cancelled' || data.status === 'Failed') {
            stopLiveUpdates();
          }
        } catch {}
      });
      es.onerror = () => {
        es.close();
        eventSource = null;
        startPollingFallback();
      };
    } catch {
      startPollingFallback();
    }
  }

  async function startTracking(rawCode) {
    const code = toEnDigits(rawCode);
    if (!code) {
      showToast('لطفاً کد پیگیری سفارش را وارد کنید.');
      return;
    }

    stopLiveUpdates();
    lastFulfillmentStatus = null;
    els.input.value = code;
    els.empty.hidden = true;
    els.error.hidden = true;
    els.result.hidden = true;
    els.loading.hidden = false;

    const url = new URL(window.location.href);
    url.searchParams.set('code', code);
    window.history.replaceState({}, '', url.toString());

    try {
      const order = await fetchOnce(code);
      renderOrder(order);
      if (order.fulfillmentStatus !== 'Completed' && order.status !== 'Cancelled' && order.status !== 'Failed') {
        startLiveStream(code);
      }
    } catch (err) {
      els.loading.hidden = true;
      els.errorText.textContent = err.message || 'خطا در پیگیری سفارش.';
      els.error.hidden = false;
    }
  }

  els.form.addEventListener('submit', (e) => {
    e.preventDefault();
    startTracking(els.input.value);
  });

  els.copyCode.addEventListener('click', async () => {
    if (!currentOrder) return;
    try {
      await navigator.clipboard.writeText(currentOrder.trackingCode);
      showToast('کد پیگیری کپی شد ✓');
    } catch {}
  });

  els.shareBtn.addEventListener('click', async () => {
    if (!currentOrder) return;
    const shareUrl = `${window.location.origin}/track?code=${encodeURIComponent(currentOrder.trackingCode)}`;
    if (navigator.share) {
      try {
        await navigator.share({ title: 'پیگیری سفارش شوگریستا', url: shareUrl });
        return;
      } catch {}
    }
    try {
      await navigator.clipboard.writeText(shareUrl);
      showToast('لینک پیگیری سفارش کپی شد ✓');
    } catch {}
  });

  els.cancelBtn.addEventListener('click', async () => {
    if (!currentOrder || !currentOrder.canCancel) return;
    const msg = currentOrder.amountPaid > 0
      ? `آیا از لغو سفارش #${currentOrder.trackingCode} مطمئن هستید؟ مبلغ پرداخت‌شده از طریق ${currentOrder.refundMethodLabel || 'کیف پول'} بازگردانده می‌شود.`
      : `آیا از لغو سفارش #${currentOrder.trackingCode} مطمئن هستید؟`;
    if (!window.confirm(msg)) return;
    els.cancelBtn.disabled = true;
    try {
      const res = await fetch(`${API_BASE}/orders/${currentOrder.id}/cancel`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ trackingCode: currentOrder.trackingCode }),
      });
      if (!res.ok) {
        const body = await res.json().catch(() => ({}));
        throw new Error(body?.detail || body?.message || 'امکان لغو این سفارش وجود ندارد.');
      }
      showToast('سفارش با موفقیت لغو شد.');
      const updated = await fetchOnce(currentOrder.trackingCode);
      renderOrder(updated);
      stopLiveUpdates();
    } catch (err) {
      showToast(err.message || 'خطا در لغو سفارش.');
    } finally {
      els.cancelBtn.disabled = false;
    }
  });

  // Auto-start if ?code=... is in URL
  const initialCode = new URLSearchParams(window.location.search).get('code');
  if (initialCode) {
    startTracking(initialCode);
  }
})();
