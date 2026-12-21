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
    steps: document.querySelectorAll('#trk-steps .trk-step'),
    stepTimes: [0, 1, 2, 3].map((i) => document.getElementById(`trk-step-time-${i}`)),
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

  function renderOrder(order) {
    const prevStage = lastFulfillmentStatus;
    lastFulfillmentStatus = order.fulfillmentStatus;
    if (prevStage && prevStage !== 'Ready' && order.fulfillmentStatus === 'Ready') {
      playReadyChime();
      showToast('سفارش شما آماده تحویل است!');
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
    const stepIdx = resolveStepIndex(order);
    const isTerminal = order.fulfillmentStatus === 'Completed' || order.status === 'Cancelled' || order.status === 'Failed';
    els.liveBadge.classList.toggle('is-done', isTerminal);
    els.liveLabel.textContent = isTerminal ? 'وضعیت نهایی' : 'بروزرسانی زنده';

    els.statusBanner.className = 'trk-status-banner';
    if (order.fulfillmentStatus === 'Ready' || order.fulfillmentStatus === 'Completed') {
      els.statusBanner.classList.add('is-ready');
    } else if (order.status === 'Cancelled' || order.status === 'Failed') {
      els.statusBanner.classList.add('is-bad');
    } else if (order.status === 'PendingPayment') {
      els.statusBanner.classList.add('is-warn');
    }

    els.statusTitle.textContent = order.fulfillmentStatusLabel || 'در حال بررسی';
    const subCopy = {
      Registered: 'سفارش شما با موفقیت دریافت شد و در صف آماده‌سازی باریستا قرار گرفت.',
      Preparing: 'باریستا در حال آماده‌سازی تازه سفارش شما با عشق است.',
      Ready: 'لطفاً با ارائه کد پیگیری به پیشخوان مراجعه کنید.',
      Completed: 'نوش جان! ممنون که کافه شوگریستا را انتخاب کردید.',
    };
    if (order.status === 'Cancelled') {
      els.statusSub.textContent = order.amountPaid > 0
        ? `این سفارش لغو شده است. بازپرداخت از طریق ${order.refundMethodLabel || 'کافه'} انجام می‌شود.`
        : 'این سفارش لغو شده است.';
    } else if (order.status === 'PendingPayment') {
      els.statusSub.textContent = 'پرداخت این سفارش هنوز تکمیل نشده است.';
    } else if (order.status === 'Failed') {
      els.statusSub.textContent = 'تراکنش پرداخت ناموفق بوده است؛ می‌توانید مجدداً از منو سفارش دهید.';
    } else {
      els.statusSub.textContent = subCopy[order.fulfillmentStatus] || 'وضعیت سفارش شما به‌صورت زنده بروزرسانی می‌شود.';
    }

    updateEta(order);

    // 4-step progress bar
    if (stepIdx < 0) {
      els.progressWrap.hidden = true;
    } else {
      els.progressWrap.hidden = false;
      const pct = [6, 36, 70, 100][stepIdx] ?? 0;
      els.progressFill.style.width = `${pct}%`;
      els.steps.forEach((li, idx) => {
        li.classList.toggle('is-done', idx < stepIdx || (stepIdx === 3 && idx === 3));
        li.classList.toggle('is-current', idx === stepIdx && stepIdx < 3);
      });
      els.stepTimes[0].textContent = formatTime(order.paidAt || order.createdAt);
      els.stepTimes[1].textContent = stepIdx >= 1 ? formatTime(order.fulfillmentUpdatedAt) : '';
      els.stepTimes[2].textContent = order.readyAt ? formatTime(order.readyAt) : '';
      els.stepTimes[3].textContent = stepIdx === 3 ? formatTime(order.fulfillmentUpdatedAt) : '';
    }

    // Meta strip
    els.serviceType.textContent = order.serviceTypeLabel || 'تحویل در کافه';
    els.createdAt.textContent = formatDateTime(order.createdAt);
    const payLabels = {
      Paid: 'پرداخت‌شده ✓',
      PartiallyPaid: 'پرداخت بخشی',
      PendingPayment: 'در انتظار پرداخت',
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
