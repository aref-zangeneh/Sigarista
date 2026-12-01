/*
 * Sugarista Live Visitor Presence Tracker (Ultra-Lightweight, Zero-Impact)
 * - Sends tiny (<300B) heartbeats every 25s ONLY while the tab is visible.
 * - Immediately pauses when the user switches tabs / locks phone.
 * - Uses navigator.sendBeacon on pagehide/unload so offline visitors vanish instantly.
 * - Never blocks rendering or throws uncaught errors.
 */
(function () {
  'use strict';

  var HEARTBEAT_MS = 25000;
  var STORAGE_KEY = 'sugarista_live_vid_v1';
  var timerId = null;
  var debounceId = null;
  var lastSignature = '';

  function getApiBase() {
    var base = (window.SUGARISTA_API_BASE_URL || '/api').replace(/\/+$/, '');
    return base;
  }

  function getVisitorId() {
    try {
      var existing = sessionStorage.getItem(STORAGE_KEY);
      if (existing) return existing;
      var id =
        'v_' +
        Date.now().toString(36) +
        '_' +
        Math.random().toString(36).slice(2, 10);
      sessionStorage.setItem(STORAGE_KEY, id);
      return id;
    } catch (_) {
      return 'v_' + Math.random().toString(36).slice(2, 12);
    }
  }

  function readLiveContext() {
    var path = window.location.pathname + window.location.search;
    var title = document.title || 'منوی شوگاریستا';
    var section = 'منوی دیجیتال';
    var viewingItem = null;
    var activeCategory = null;
    var cartItemCount = 0;
    var cartTotal = 0;
    var customerName = null;
    var customerPhone = null;

    // 1. Read Alpine store/root state if mounted (non-intrusive, read-only)
    try {
      var root = document.querySelector('[x-data]');
      var data = root && root._x_dataStack && root._x_dataStack[0];
      if (data) {
        if (data.selectedItem && data.selectedItem.persianName) {
          viewingItem = data.selectedItem.persianName;
          section = 'مشاهده محصول';
        } else if (data.cartDrawerOpen) {
          section = data.cartView === 'checkout' ? 'تسویه حساب / پرداخت' : 'سبد خرید';
        } else if (data.activeCategoryName || data.selectedCategoryName) {
          activeCategory = data.activeCategoryName || data.selectedCategoryName;
          section = 'مرور دسته‌بندی';
        } else if (data.activeCategory && Array.isArray(data.categories)) {
          var cat = data.categories.find(function (c) {
            return c && (c.slug === data.activeCategory || c.id === data.activeCategory);
          });
          if (cat && cat.name) {
            activeCategory = cat.name;
            section = 'مرور دسته‌بندی';
          }
        }

        if (Array.isArray(data.cart)) {
          for (var i = 0; i < data.cart.length; i++) {
            var line = data.cart[i];
            var qty = Number(line && line.quantity) || 0;
            var price = Number(line && line.unitPrice) || 0;
            cartItemCount += qty;
            cartTotal += qty * price;
          }
        }

        if (data.customerAuth && data.customerAuth.customer) {
          customerName = data.customerAuth.customer.persianName || null;
          customerPhone = data.customerAuth.customer.phoneNumber || null;
        } else if (data.checkoutForm) {
          if (data.checkoutForm.customerName) customerName = data.checkoutForm.customerName;
          if (data.checkoutForm.customerPhone) customerPhone = data.checkoutForm.customerPhone;
        }
      }
    } catch (_) {
      // Ignore any DOM/Alpine timing edge cases
    }

    // 2. Fallback: read cart from localStorage if Alpine wasn't ready
    if (cartItemCount === 0) {
      try {
        var rawCart = localStorage.getItem('sugarista_cart');
        if (rawCart) {
          var parsed = JSON.parse(rawCart);
          if (Array.isArray(parsed)) {
            for (var j = 0; j < parsed.length; j++) {
              var q = Number(parsed[j] && parsed[j].quantity) || 0;
              var p = Number(parsed[j] && parsed[j].unitPrice) || 0;
              cartItemCount += q;
              cartTotal += q * p;
            }
          }
        }
      } catch (_) {}
    }

    return {
      visitorId: getVisitorId(),
      currentPath: path,
      pageTitle: title,
      currentSection: section,
      viewingItemName: viewingItem,
      activeCategoryName: activeCategory,
      cartItemCount: cartItemCount,
      cartTotal: Math.round(cartTotal),
      customerName: customerName,
      customerPhone: customerPhone,
      screenResolution: window.screen ? window.screen.width + '×' + window.screen.height : null,
      referrer: document.referrer || null,
    };
  }

  function sendHeartbeat(force) {
    if (document.visibilityState !== 'visible') return;
    var payload = readLiveContext();
    var sig =
      payload.currentPath +
      '|' +
      (payload.currentSection || '') +
      '|' +
      (payload.viewingItemName || '') +
      '|' +
      (payload.activeCategoryName || '') +
      '|' +
      payload.cartItemCount;

    if (!force && sig === lastSignature) return;
    lastSignature = sig;

    try {
      fetch(getApiBase() + '/public/presence/heartbeat', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(payload),
        keepalive: true,
        credentials: 'omit',
      }).catch(function () {});
    } catch (_) {}
  }

  function scheduleReactivePing() {
    if (debounceId) clearTimeout(debounceId);
    debounceId = setTimeout(function () {
      sendHeartbeat(false);
    }, 1500);
  }

  function sendLeave() {
    try {
      var body = JSON.stringify({ visitorId: getVisitorId() });
      var url = getApiBase() + '/public/presence/leave';
      if (navigator.sendBeacon) {
        var blob = new Blob([body], { type: 'application/json' });
        navigator.sendBeacon(url, blob);
      }
    } catch (_) {}
  }

  function startLoop() {
    if (timerId) clearInterval(timerId);
    timerId = setInterval(function () {
      sendHeartbeat(true);
    }, HEARTBEAT_MS);
  }

  document.addEventListener('visibilitychange', function () {
    if (document.visibilityState === 'visible') {
      sendHeartbeat(true);
      startLoop();
    } else if (timerId) {
      clearInterval(timerId);
      timerId = null;
    }
  });

  window.addEventListener('pagehide', sendLeave);
  window.addEventListener('click', scheduleReactivePing, { passive: true });
  window.addEventListener('popstate', scheduleReactivePing);

  // Initial lightweight ping once DOM settles
  setTimeout(function () {
    sendHeartbeat(true);
    startLoop();
  }, 800);
})();
