(function () {
  "use strict";

  const API_BASE = (window.SUGARISTA_API_BASE_URL || "/api").replace(/\/$/, "");
  const CART_KEY = "sugarista_cart";
  const TEHRAN_DEFAULT = [35.7219, 51.3347];

  const state = {
    cart: [],
    locationConfig: null,
    siteSettings: null,
    auth: null,
    profile: null,
    addresses: [],
    selectedShippingAddressId: null,
    selectedBillingAddressId: null,
    billingSameAsShipping: true,
    evaluation: null,
    selectedDeliveryMethodId: null,
    pickupSchedule: null,
    pickupMode: "asap",
    selectedPickupDate: null,
    selectedDeliverySlot: null,
    walletBalance: 0,
    loyaltyPoints: 0,
    submitting: false,
    pendingPriceAccept: false,
    idempotencyKey: null,
    // Map modal state
    mapInstance: null,
    mapLeaflet: null,
    mapMarker: null,
    modalLat: null,
    modalLng: null,
    modalTraffic: null,
    modalOddEven: null,
    neshanSdkPromise: null,
  };

  const $ = (id) => document.getElementById(id);

  function toPersianDigits(val) {
    return String(val ?? "").replace(/\d/g, (d) => "۰۱۲۳۴۵۶۷۸۹"[Number(d)]);
  }

  function toEnglishDigits(val) {
    return String(val ?? "")
      .replace(/[۰-۹]/g, (d) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(d)))
      .replace(/[٠-٩]/g, (d) => String("٠١٢٣٤٥٦٧٨٩".indexOf(d)));
  }

  function formatToman(amount) {
    const num = Math.round(Number(amount || 0));
    return `${toPersianDigits(num.toLocaleString("en-US"))} تومان`;
  }

  function escapeHtml(str) {
    return String(str ?? "")
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  async function apiFetch(path, options = {}) {
    const res = await fetch(`${API_BASE}${path}`, {
      credentials: "same-origin",
      headers: {
        "Content-Type": "application/json",
        Accept: "application/json",
        ...(options.headers || {}),
      },
      ...options,
      body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
    });
    if (res.status === 204) return null;
    const text = await res.text();
    let data = null;
    try {
      data = text ? JSON.parse(text) : null;
    } catch {
      data = { message: text };
    }
    if (!res.ok) {
      const err = new Error(data?.detail || data?.message || data?.title || `خطای سرور (${res.status})`);
      err.status = res.status;
      err.payload = data;
      throw err;
    }
    return data;
  }

  function showGlobalError(msg) {
    const el = $("co-global-error");
    if (!msg) {
      el.hidden = true;
      return;
    }
    el.textContent = msg;
    el.hidden = false;
    el.scrollIntoView({ behavior: "smooth", block: "nearest" });
  }

  function showGlobalSuccess(msg) {
    const el = $("co-global-success");
    if (!msg) {
      el.hidden = true;
      return;
    }
    el.textContent = msg;
    el.hidden = false;
  }

  function loadCart() {
    try {
      const raw = JSON.parse(localStorage.getItem(CART_KEY) || "[]");
      state.cart = Array.isArray(raw) ? raw.filter((l) => l && l.menuItemId && Number(l.quantity) > 0) : [];
    } catch {
      state.cart = [];
    }
  }

  function saveCart() {
    try {
      localStorage.setItem(CART_KEY, JSON.stringify(state.cart));
    } catch {}
    state.idempotencyKey = null;
  }

  function cartSubtotal() {
    return state.cart.reduce((sum, l) => sum + Number(l.unitPrice || 0) * Number(l.quantity || 1), 0);
  }

  // Theme toggle
  function initThemeToggle() {
    const icon = $("co-theme-icon");
    const renderIcon = () => {
      const dark = document.documentElement.dataset.theme === "dark";
      icon.innerHTML = dark
        ? '<circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M4.93 4.93l1.41 1.41M17.66 17.66l1.41 1.41M2 12h2M20 12h2M6.34 17.66l-1.41 1.41M19.07 4.93l-1.41 1.41"/>'
        : '<path d="M21 12.79A9 9 0 1 1 11.21 3 7 7 0 0 0 21 12.79z"/>';
    };
    renderIcon();
    $("co-theme-btn")?.addEventListener("click", () => {
      const next = document.documentElement.dataset.theme === "dark" ? "light" : "dark";
      document.documentElement.dataset.theme = next;
      try {
        localStorage.setItem("sugarista_theme_pref", JSON.stringify({ mode: "manual", value: next }));
      } catch {}
      renderIcon();
    });
  }

  // Neshan Leaflet SDK loader (progressive upgrade over local Leaflet)
  function loadNeshanSdk() {
    if (window.__sgNeshanCheckoutReady && window.L && window.L.Map) return Promise.resolve(window.L);
    if (state.neshanSdkPromise) return state.neshanSdkPromise;

    state.neshanSdkPromise = new Promise((resolve) => {
      if (!document.getElementById("sg-neshan-css")) {
        const link = document.createElement("link");
        link.id = "sg-neshan-css";
        link.rel = "stylesheet";
        link.href = "https://static.neshan.org/sdk/leaflet/v1.9.4/neshan-sdk/v1.0.8/index.css";
        document.head.appendChild(link);
      }
      const script = document.createElement("script");
      script.src = "https://static.neshan.org/sdk/leaflet/v1.9.4/neshan-sdk/v1.0.8/index.js";
      script.async = true;
      const timer = setTimeout(() => resolve(window.L || null), 4500);
      script.onload = () => {
        clearTimeout(timer);
        window.__sgNeshanCheckoutReady = true;
        resolve(window.L || null);
      };
      script.onerror = () => {
        clearTimeout(timer);
        resolve(window.L || null);
      };
      document.head.appendChild(script);
    });
    return state.neshanSdkPromise;
  }

  function renderCartVisibility() {
    const hasCart = state.cart.length > 0;
    $("co-empty-cart").hidden = hasCart;
    $("co-step-delivery").hidden = !hasCart;
    $("co-step-extras").hidden = !hasCart;
    $("co-summary-col").hidden = !hasCart;
    renderSummary();
  }

  function renderAuthSection() {
    const loggedIn = Boolean(state.auth && state.auth.customerId);
    $("co-auth-logged-in").hidden = !loggedIn;
    $("co-auth-guest").hidden = loggedIn;
    $("co-add-addr-btn").hidden = !loggedIn;
    $("co-addr-login-hint").hidden = loggedIn;
    $("co-addresses-wrap").hidden = !loggedIn;

    if (loggedIn) {
      const name = state.profile?.persianName || state.auth.persianName || "مشتری گرامی";
      const phone = state.profile?.phoneNumber || state.auth.phoneNumber || "";
      $("co-profile-name").textContent = name;
      $("co-profile-phone").textContent = phone;
      const extraParts = [];
      if (state.profile?.email) extraParts.push(state.profile.email);
      if (Number(state.profile?.loyaltyPoints || 0) > 0) {
        extraParts.push(`امتیاز باشگاه: ${toPersianDigits(state.profile.loyaltyPoints)}`);
      }
      $("co-profile-extra").textContent = extraParts.join(" · ");

      $("co-prof-name-input").value = name === phone ? "" : name;
      $("co-prof-email-input").value = state.profile?.email || "";
    }
  }

  function renderAddresses() {
    const listEl = $("co-addresses-list");
    const emptyEl = $("co-addresses-empty");
    const billSavedEl = $("co-billing-saved-list");

    const shippingCandidates = state.addresses.filter((a) => a.addressKind !== "Billing");
    const billingCandidates = state.addresses.filter((a) => a.addressKind !== "Shipping");

    if (!state.addresses.length) {
      listEl.innerHTML = "";
      emptyEl.hidden = false;
      billSavedEl.innerHTML = "";
      return;
    }

    emptyEl.hidden = true;
    const renderItems = shippingCandidates.length ? shippingCandidates : state.addresses;

    listEl.innerHTML = renderItems
      .map((a) => {
        const selected = a.id === state.selectedShippingAddressId;
        const zonePill = a.tehranZone ? `<span class="co-pill co-pill--accent">منطقه ${toPersianDigits(a.tehranZone)} تهران</span>` : "";
        const distPill = a.straightLineDistanceKm != null ? `<span class="co-pill">${toPersianDigits(a.straightLineDistanceKm)} کیلومتر</span>` : "";
        const defPill = a.isDefaultShipping ? `<span class="co-pill co-pill--ok">پیش‌فرض ارسال</span>` : "";
        const details = [a.formattedAddress, a.plaque ? `پلاک ${a.plaque}` : "", a.unit ? `واحد ${a.unit}` : ""].filter(Boolean).join("، ");
        return `
          <article class="co-addr-card ${selected ? "is-selected" : ""}" data-select-addr="${a.id}">
            <div class="co-addr-top">
              <strong>${escapeHtml(a.title)}</strong>
              <div class="co-addr-pills">${defPill}${zonePill}${distPill}</div>
            </div>
            <div class="co-addr-body">
              <div>${escapeHtml(details)}</div>
              <div>گیرنده: ${escapeHtml(a.recipientName)} · <span dir="ltr">${escapeHtml(a.recipientPhone)}</span></div>
            </div>
            <div class="co-addr-foot">
              <span>${selected ? "✓ انتخاب شده" : "کلیک برای انتخاب"}</span>
              <div class="co-addr-foot-actions">
                <button type="button" class="co-link-btn" data-edit-addr="${a.id}">ویرایش</button>
                <button type="button" class="co-link-btn co-link-btn--danger" data-del-addr="${a.id}">حذف</button>
              </div>
            </div>
          </article>
        `;
      })
      .join("");

    // Wire address click / edit / delete
    listEl.querySelectorAll("[data-select-addr]").forEach((card) => {
      card.addEventListener("click", (e) => {
        if (e.target.closest("button")) return;
        const id = card.getAttribute("data-select-addr");
        if (id && id !== state.selectedShippingAddressId) {
          state.selectedShippingAddressId = id;
          renderAddresses();
          evaluateDelivery();
        }
      });
    });

    listEl.querySelectorAll("[data-edit-addr]").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        const addr = state.addresses.find((x) => x.id === btn.getAttribute("data-edit-addr"));
        if (addr) openAddressModal(addr);
      });
    });

    listEl.querySelectorAll("[data-del-addr]").forEach((btn) => {
      btn.addEventListener("click", async (e) => {
        e.stopPropagation();
        const id = btn.getAttribute("data-del-addr");
        if (!id || !window.confirm("این آدرس حذف شود؟")) return;
        try {
          await apiFetch(`/customers/me/addresses/${id}`, { method: "DELETE" });
          await loadAddresses();
          await evaluateDelivery();
        } catch (err) {
          showGlobalError(err.message);
        }
      });
    });

    // Billing saved selector pills
    if (billingCandidates.length) {
      billSavedEl.innerHTML =
        billingCandidates
          .map(
            (a) => `
          <button type="button" class="co-tab-btn ${state.selectedBillingAddressId === a.id ? "is-active" : ""}" data-select-bill="${a.id}">
            ${escapeHtml(a.title)} ${a.postalCode ? `(${escapeHtml(a.postalCode)})` : ""}
          </button>
        `,
          )
          .join("") +
        `<button type="button" class="co-tab-btn ${!state.selectedBillingAddressId ? "is-active" : ""}" data-select-bill="">+ ورود آدرس صورتحساب جدید</button>`;

      billSavedEl.querySelectorAll("[data-select-bill]").forEach((btn) => {
        btn.addEventListener("click", () => {
          state.selectedBillingAddressId = btn.getAttribute("data-select-bill") || null;
          $("co-billing-inline-box").hidden = Boolean(state.selectedBillingAddressId);
          renderAddresses();
        });
      });
      $("co-billing-inline-box").hidden = Boolean(state.selectedBillingAddressId);
    } else {
      billSavedEl.innerHTML = "";
      $("co-billing-inline-box").hidden = false;
    }
  }

  async function evaluateDelivery() {
    if (!state.cart.length) return;
    $("co-delivery-loading").hidden = false;
    try {
      const payload = {
        items: state.cart.map((l) => ({
          menuItemId: l.menuItemId,
          quantity: Number(l.quantity || 1),
          unitPrice: Number(l.unitPrice || 0),
        })),
        cartSubtotal: cartSubtotal(),
        addressId: state.selectedShippingAddressId || null,
      };
      const res = await apiFetch("/locations/evaluate-delivery", { method: "POST", body: payload });
      state.evaluation = res;

      const methods = Array.isArray(res?.methods) ? res.methods : [];
      const currentValid = methods.find((m) => m.deliveryMethodId === state.selectedDeliveryMethodId && m.isEligible);
      if (!currentValid) {
        state.selectedDeliveryMethodId = res?.recommendedMethodId || methods.find((m) => m.isEligible)?.deliveryMethodId || null;
      }

      renderDeliveryMethods();
      renderSummary();
    } catch (err) {
      showGlobalError(err.message);
    } finally {
      $("co-delivery-loading").hidden = true;
    }
  }

  function renderDeliveryMethods() {
    const container = $("co-delivery-methods-list");
    const methods = state.evaluation?.methods || [];

    if (!methods.length) {
      container.innerHTML = `<div class="co-info-banner">روش ارسال آنلاینی در پنل تعریف نشده است — سفارش شما به‌صورت تحویل حضوری ثبت می‌شود.</div>`;
      $("co-pickup-box").hidden = false;
      return;
    }

    const pickupFallback = methods.find((m) => !m.requiresAddress && m.isEligible);

    container.innerHTML = methods
      .map((m) => {
        const isSelected = m.deliveryMethodId === state.selectedDeliveryMethodId && m.isEligible;
        const feeText = m.isFreeDelivery || Number(m.computedFee) <= 0 ? "رایگان" : formatToman(m.computedFee);
        const etaText =
          m.estimatedMinutesMin && m.estimatedMinutesMax
            ? `⏱ حدود ${toPersianDigits(m.estimatedMinutesMin)} تا ${toPersianDigits(m.estimatedMinutesMax)} دقیقه`
            : "";
        const distText = m.distanceKm != null && m.requiresAddress ? `📏 ${toPersianDigits(m.distanceKm)} کیلومتر` : "";
        const zoneText = m.matchedZoneLabel ? `📍 ${escapeHtml(m.matchedZoneLabel)}` : "";

        let blockHtml = "";
        if (!m.isEligible) {
          const itemsList =
            Array.isArray(m.restrictedItems) && m.restrictedItems.length
              ? `<ul class="co-restricted-list">${m.restrictedItems
                  .map((ri) => `<li><strong>${escapeHtml(ri.persianName)}</strong>: ${escapeHtml(ri.reason)}</li>`)
                  .join("")}</ul>`
              : "";

          const recoveryBtns = [];
          if (m.canRemoveRestrictedItemsToUnlock && Array.isArray(m.restrictedItems) && m.restrictedItems.length) {
            const idsAttr = m.restrictedItems.map((ri) => ri.menuItemId).join(",");
            recoveryBtns.push(
              `<button type="button" class="co-btn co-btn--primary co-btn--sm" data-remove-restricted="${idsAttr}">حذف اقلام غیرقابل ارسال (${toPersianDigits(m.restrictedItems.length)} مورد)</button>`,
            );
          }
          if (pickupFallback) {
            recoveryBtns.push(
              `<button type="button" class="co-btn co-btn--ghost co-btn--sm" data-switch-pickup="${pickupFallback.deliveryMethodId}">تغییر به ${escapeHtml(pickupFallback.persianName)}</button>`,
            );
          }
          if (m.ineligibleReasonCode === "OUT_OF_RADIUS" || m.ineligibleReasonCode === "ZONE_NOT_COVERED") {
            recoveryBtns.push(`<button type="button" class="co-btn co-btn--ghost co-btn--sm" data-scroll-addr="1">تغییر آدرس ارسال</button>`);
          }
          if (m.ineligibleReasonCode === "LOGIN_REQUIRED") {
            recoveryBtns.push(`<button type="button" class="co-btn co-btn--primary co-btn--sm" data-focus-otp="1">ورود با موبایل</button>`);
          }
          if (m.ineligibleReasonCode === "ADDRESS_REQUIRED" && state.auth) {
            recoveryBtns.push(`<button type="button" class="co-btn co-btn--primary co-btn--sm" data-open-add-addr="1">+ انتخاب آدرس روی نقشه نشان</button>`);
          }

          blockHtml = `
            <div class="co-method-block-box">
              <div><strong>⚠ قابل انتخاب نیست:</strong> ${escapeHtml(m.ineligibleMessage || "خارج از محدوده ارسال")}</div>
              ${itemsList}
              ${recoveryBtns.length ? `<div class="co-recovery-actions">${recoveryBtns.join("")}</div>` : ""}
            </div>
          `;
        }

        return `
          <div class="co-method-card ${m.isEligible ? "is-eligible" : "is-blocked"} ${isSelected ? "is-selected" : ""}" data-method-id="${m.deliveryMethodId}" data-eligible="${m.isEligible ? "1" : "0"}">
            <div class="co-method-top">
              <div class="co-method-title">
                <input type="radio" name="co_delivery_method" ${isSelected ? "checked" : ""} ${m.isEligible ? "" : "disabled"} />
                <div>
                  <strong>${escapeHtml(m.persianName)}</strong>
                  ${m.description ? `<p class="co-muted">${escapeHtml(m.description)}</p>` : ""}
                </div>
              </div>
              <span class="co-method-fee ${m.isFreeDelivery || Number(m.computedFee) <= 0 ? "is-free" : ""}">${feeText}</span>
            </div>
            <div class="co-method-meta">
              ${zoneText ? `<span>${zoneText}</span>` : ""}
              ${distText ? `<span>${distText}</span>` : ""}
              ${etaText ? `<span>${etaText}</span>` : ""}
              ${m.freeDeliveryRemaining > 0 ? `<span class="co-pill co-pill--ok">${formatToman(m.freeDeliveryRemaining)} تا ارسال رایگان</span>` : ""}
            </div>
            ${blockHtml}
          </div>
        `;
      })
      .join("");

    // Wire selection & recovery actions
    container.querySelectorAll(".co-method-card[data-eligible='1']").forEach((card) => {
      card.addEventListener("click", () => {
        state.selectedDeliveryMethodId = card.getAttribute("data-method-id");
        renderDeliveryMethods();
        renderSummary();
      });
    });

    container.querySelectorAll("[data-remove-restricted]").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        const blockedSet = new Set((btn.getAttribute("data-remove-restricted") || "").split(",").filter(Boolean));
        state.cart = state.cart.filter((line) => !blockedSet.has(line.menuItemId));
        saveCart();
        renderCartVisibility();
        evaluateDelivery();
        showGlobalSuccess("اقلام غیرقابل ارسال از سبد حذف شدند و روش ارسال پیک برای شما فعال شد.");
      });
    });

    container.querySelectorAll("[data-switch-pickup]").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        state.selectedDeliveryMethodId = btn.getAttribute("data-switch-pickup");
        renderDeliveryMethods();
        renderSummary();
      });
    });

    container.querySelectorAll("[data-scroll-addr]").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        $("addresses")?.scrollIntoView({ behavior: "smooth" });
      });
    });

    container.querySelectorAll("[data-focus-otp]").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        $("co-step-account")?.scrollIntoView({ behavior: "smooth" });
        $("co-otp-phone")?.focus();
      });
    });

    container.querySelectorAll("[data-open-add-addr]").forEach((btn) => {
      btn.addEventListener("click", (e) => {
        e.stopPropagation();
        openAddressModal(null);
      });
    });

    // Toggle pickup box & personal cup option based on selected method
    const selectedMethod = methods.find((m) => m.deliveryMethodId === state.selectedDeliveryMethodId);
    const isPickup = !selectedMethod || !selectedMethod.requiresAddress;
    $("co-pickup-box").hidden = !isPickup;
    $("co-cup-wrap").hidden = !isPickup || !state.siteSettings?.personalCupDiscountEnabled;
  }

  function renderSummary() {
    const itemsEl = $("co-summary-items");
    const totalQty = state.cart.reduce((s, l) => s + Number(l.quantity || 1), 0);
    $("co-summary-count").textContent = `${toPersianDigits(totalQty)} قلم`;

    itemsEl.innerHTML = state.cart
      .map(
        (line, idx) => `
      <div class="co-line">
        <div class="co-line-info">
          <strong>${escapeHtml(line.persianName || line.name || "آیتم")}</strong>
          <small>${escapeHtml([line.sizeLabel, ...(line.optionLabels || []), ...(line.modifierLabels || [])].filter(Boolean).join(" · "))}</small>
        </div>
        <div class="co-line-right">
          <strong>${formatToman(Number(line.unitPrice || 0) * Number(line.quantity || 1))}</strong>
          <div class="co-qty-ctrl">
            <button type="button" data-qty-dec="${idx}" aria-label="کاهش">−</button>
            <span>${toPersianDigits(line.quantity)}</span>
            <button type="button" data-qty-inc="${idx}" aria-label="افزایش">+</button>
          </div>
        </div>
      </div>
    `,
      )
      .join("");

    itemsEl.querySelectorAll("[data-qty-dec]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const i = Number(btn.getAttribute("data-qty-dec"));
        if (state.cart[i].quantity > 1) state.cart[i].quantity -= 1;
        else state.cart.splice(i, 1);
        saveCart();
        renderCartVisibility();
        evaluateDelivery();
      });
    });

    itemsEl.querySelectorAll("[data-qty-inc]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const i = Number(btn.getAttribute("data-qty-inc"));
        state.cart[i].quantity += 1;
        saveCart();
        renderCartVisibility();
        evaluateDelivery();
      });
    });

    const sub = cartSubtotal();
    const methods = state.evaluation?.methods || [];
    const selectedMethod = methods.find((m) => m.deliveryMethodId === state.selectedDeliveryMethodId && m.isEligible);
    const fee = selectedMethod ? Number(selectedMethod.computedFee || 0) : 0;

    $("co-subtotal-val").textContent = formatToman(sub);
    $("co-delivery-fee-label").textContent = selectedMethod ? `ارسال (${selectedMethod.persianName})` : "هزینه ارسال";
    $("co-delivery-fee-val").textContent = selectedMethod
      ? fee <= 0
        ? "رایگان"
        : formatToman(fee)
      : methods.length
        ? "روش ارسال را انتخاب کنید"
        : "رایگان";

    const freeEl = $("co-free-progress");
    if (selectedMethod && selectedMethod.freeDeliveryRemaining > 0) {
      freeEl.textContent = `🎉 فقط ${formatToman(selectedMethod.freeDeliveryRemaining)} دیگر اضافه کنید تا ارسال رایگان شود!`;
      freeEl.hidden = false;
    } else {
      freeEl.hidden = true;
    }

    $("co-grand-total-val").textContent = formatToman(sub + fee);

    const hasMethods = methods.length > 0;
    $("co-submit-btn").disabled = state.submitting || !state.cart.length || (hasMethods && !selectedMethod);
  }

  // ---- Interactive Neshan Map Modal ----
  async function openAddressModal(existingAddress) {
    $("co-addr-form-error").hidden = true;
    $("co-addr-modal-title").textContent = existingAddress ? "ویرایش آدرس روی نقشه نشان" : "ثبت آدرس جدید روی نقشه نشان";
    $("co-addr-id").value = existingAddress?.id || "";
    $("co-addr-title").value = existingAddress?.title || "";
    $("co-addr-kind").value = existingAddress?.addressKind || "Both";
    $("co-addr-recipient").value = existingAddress?.recipientName || state.profile?.persianName || state.auth?.persianName || "";
    $("co-addr-phone").value = existingAddress?.recipientPhone || state.profile?.phoneNumber || state.auth?.phoneNumber || "";
    $("co-addr-zone").value = existingAddress?.tehranZone ? String(existingAddress.tehranZone) : "";
    $("co-addr-neighborhood").value = existingAddress?.neighborhood || "";
    $("co-addr-formatted").value = existingAddress?.formattedAddress || "";
    $("co-addr-plaque").value = existingAddress?.plaque || "";
    $("co-addr-unit").value = existingAddress?.unit || "";
    $("co-addr-postal").value = existingAddress?.postalCode || "";
    $("co-addr-notes").value = existingAddress?.notes || "";
    $("co-addr-def-ship").checked = existingAddress ? Boolean(existingAddress.isDefaultShipping) : true;
    $("co-addr-def-bill").checked = existingAddress ? Boolean(existingAddress.isDefaultBilling) : false;

    state.modalLat = existingAddress?.latitude ?? state.locationConfig?.cafeLatitude ?? TEHRAN_DEFAULT[0];
    state.modalLng = existingAddress?.longitude ?? state.locationConfig?.cafeLongitude ?? TEHRAN_DEFAULT[1];
    state.modalTraffic = existingAddress?.inTrafficZone ?? null;
    state.modalOddEven = existingAddress?.inOddEvenZone ?? null;
    renderModalZonePills();

    $("co-addr-modal").hidden = false;
    await initModalMap(state.modalLat, state.modalLng);
  }

  function closeAddressModal() {
    $("co-addr-modal").hidden = true;
  }

  function renderModalZonePills() {
    const el = $("co-addr-zone-pills");
    const pills = [];
    const z = $("co-addr-zone").value;
    if (z) pills.push(`<span class="co-pill co-pill--accent">منطقه ${toPersianDigits(z)} تهران</span>`);
    if (state.modalTraffic === true) pills.push(`<span class="co-pill">در محدوده طرح ترافیک</span>`);
    if (state.modalOddEven === true) pills.push(`<span class="co-pill">در محدوده کنترل آلودگی هوا</span>`);
    if (state.modalLat && state.modalLng) {
      pills.push(`<span class="co-pill" dir="ltr">${Number(state.modalLat).toFixed(5)}, ${Number(state.modalLng).toFixed(5)}</span>`);
    }
    el.innerHTML = pills.join("");
    el.hidden = pills.length === 0;
  }

  async function initModalMap(lat, lng) {
    const container = $("co-map-canvas");
    if (state.mapInstance) {
      state.mapInstance.setView([lat, lng], 15);
      if (state.mapMarker) state.mapMarker.setLatLng([lat, lng]);
      setTimeout(() => state.mapInstance?.invalidateSize(), 120);
      return;
    }

    const webKey = (state.locationConfig?.neshanWebMapKey || "").trim();
    let L = window.L;
    let map = null;

    if (webKey) {
      const NeshanL = await loadNeshanSdk();
      if (NeshanL) {
        try {
          const isDark = document.documentElement.dataset.theme === "dark";
          map = new NeshanL.Map(container, {
            key: webKey,
            maptype: isDark ? "standard-night" : "dreamy",
            poi: true,
            traffic: false,
            center: [lat, lng],
            zoom: 15,
          });
          L = NeshanL;
          $("co-map-status-badge").textContent = "نقشه نشان · پین را بکشید یا کلیک کنید";
        } catch {
          map = null;
        }
      }
    }

    if (!map && window.L) {
      L = window.L;
      map = L.map(container, { center: [lat, lng], zoom: 15 });
      L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
        maxZoom: 19,
        attribution: "&copy; OpenStreetMap",
      }).addTo(map);
    }

    if (!map) return;

    const pinIcon = L.divIcon({
      className: "co-pin-icon",
      html: '<div class="co-pin-dot"></div>',
      iconSize: [24, 24],
      iconAnchor: [12, 24],
    });

    const marker = L.marker([lat, lng], { draggable: true, icon: pinIcon }).addTo(map);
    marker.on("dragend", () => {
      const pos = marker.getLatLng();
      setModalCoordinates(pos.lat, pos.lng, true);
    });
    map.on("click", (e) => {
      setModalCoordinates(e.latlng.lat, e.latlng.lng, true);
    });

    state.mapInstance = map;
    state.mapLeaflet = L;
    state.mapMarker = marker;
    setTimeout(() => map.invalidateSize(), 150);
  }

  async function setModalCoordinates(lat, lng, doReverse) {
    state.modalLat = Number(Number(lat).toFixed(6));
    state.modalLng = Number(Number(lng).toFixed(6));
    if (state.mapMarker) state.mapMarker.setLatLng([state.modalLat, state.modalLng]);
    renderModalZonePills();

    if (!doReverse) return;
    $("co-map-status-badge").textContent = "در حال تشخیص آدرس و منطقه تهران…";
    try {
      const rev = await apiFetch(`/locations/reverse?lat=${state.modalLat}&lng=${state.modalLng}`);
      if (rev?.success) {
        if (rev.formattedAddress) $("co-addr-formatted").value = rev.formattedAddress;
        if (rev.neighbourhood) $("co-addr-neighborhood").value = rev.neighbourhood;
        if (rev.tehranZone) $("co-addr-zone").value = String(rev.tehranZone);
        state.modalTraffic = rev.inTrafficZone ?? null;
        state.modalOddEven = rev.inOddEvenZone ?? null;
        renderModalZonePills();
        $("co-map-status-badge").textContent = rev.tehranZone
          ? `✓ منطقه ${toPersianDigits(rev.tehranZone)} تهران شناسایی شد`
          : "✓ آدرس از نقشه دریافت شد";
      } else {
        $("co-map-status-badge").textContent = "موقعیت ثبت شد (آدرس را دستی تکمیل کنید)";
      }
    } catch {
      $("co-map-status-badge").textContent = "موقعیت ثبت شد";
    }
  }

  // ---- Data Loaders ----
  async function loadAddresses() {
    if (!state.auth) {
      state.addresses = [];
      state.selectedShippingAddressId = null;
      state.selectedBillingAddressId = null;
      renderAddresses();
      return;
    }
    try {
      const rows = await apiFetch("/customers/me/addresses");
      state.addresses = Array.isArray(rows) ? rows : [];
      if (!state.addresses.some((a) => a.id === state.selectedShippingAddressId)) {
        const defShip = state.addresses.find((a) => a.isDefaultShipping) || state.addresses.find((a) => a.addressKind !== "Billing") || state.addresses[0];
        state.selectedShippingAddressId = defShip?.id || null;
      }
      if (!state.addresses.some((a) => a.id === state.selectedBillingAddressId)) {
        const defBill = state.addresses.find((a) => a.isDefaultBilling && a.id !== state.selectedShippingAddressId);
        state.selectedBillingAddressId = defBill?.id || null;
      }
      renderAddresses();
    } catch {
      state.addresses = [];
      renderAddresses();
    }
  }

  async function loadAuthAndProfile() {
    try {
      state.auth = await apiFetch("/customers/auth/me");
    } catch {
      state.auth = null;
    }

    if (state.auth?.customerId) {
      try {
        state.profile = await apiFetch("/customers/me/profile");
      } catch {
        state.profile = null;
      }
      // Load wallet & loyalty balance
      try {
        const club = await apiFetch("/customers/profile", {
          method: "POST",
          body: { phoneNumber: state.auth.phoneNumber },
        });
        state.walletBalance = Number(club?.walletBalance || 0);
        state.loyaltyPoints = Number(club?.loyaltyPoints || state.profile?.loyaltyPoints || 0);
        if (state.walletBalance > 0 && state.siteSettings?.walletEnabled) {
          $("co-wallet-wrap").hidden = false;
          $("co-wallet-label").textContent = `استفاده از کیف پول (موجودی: ${formatToman(state.walletBalance)})`;
        }
        if (state.loyaltyPoints > 0 && state.siteSettings?.loyaltyEnabled) {
          $("co-loyalty-wrap").hidden = false;
          $("co-loyalty-label").textContent = `مصرف امتیاز وفاداری (موجودی: ${toPersianDigits(state.loyaltyPoints)} امتیاز)`;
          $("co-redeem-points").max = String(Math.floor(state.loyaltyPoints));
        }
      } catch {}
    } else {
      state.profile = null;
    }

    renderAuthSection();
    await loadAddresses();
  }

  async function loadPickupSlots() {
    try {
      const sched = await apiFetch("/orders/pickup-slots");
      state.pickupSchedule = sched;
      if (sched?.enabled && Array.isArray(sched.days) && sched.days.length) {
        $("co-pickup-slots-wrap").hidden = false;
        const firstOpen = sched.days.find((d) => d.isOpen) || sched.days[0];
        state.selectedPickupDate = firstOpen?.date || null;
        renderPickupSlots();
      }
    } catch {}
  }

  function renderPickupSlots() {
    const daysEl = $("co-pickup-days");
    const timesEl = $("co-pickup-times");
    const days = state.pickupSchedule?.days || [];
    daysEl.innerHTML = days
      .map(
        (d) => `
      <button type="button" class="co-tab-btn ${state.selectedPickupDate === d.date ? "is-active" : ""}" data-pday="${d.date}" ${d.isOpen ? "" : "disabled"}>
        ${escapeHtml(d.weekdayLabel)} ${escapeHtml(d.dateLabel)}${d.isOpen ? "" : " (تعطیل)"}
      </button>
    `,
      )
      .join("");
    daysEl.querySelectorAll("[data-pday]").forEach((btn) => {
      btn.addEventListener("click", () => {
        state.selectedPickupDate = btn.getAttribute("data-pday");
        state.selectedDeliverySlot = null;
        renderPickupSlots();
      });
    });

    const activeDay = days.find((d) => d.date === state.selectedPickupDate);
    const slots = activeDay?.slots || [];
    timesEl.innerHTML = slots.length
      ? slots
          .map(
            (s) => `
        <button type="button" class="co-tab-btn ${state.selectedDeliverySlot === s.deliveryAt ? "is-active" : ""}" data-pslot="${s.deliveryAt}" ${s.isFull ? "disabled" : ""}>
          ${escapeHtml(s.timeLabel)}${s.isFull ? " (تکمیل)" : ""}
        </button>
      `,
          )
          .join("")
      : `<span class="co-muted">برای این روز بازه خالی نمانده است.</span>`;

    timesEl.querySelectorAll("[data-pslot]").forEach((btn) => {
      btn.addEventListener("click", () => {
        state.selectedDeliverySlot = btn.getAttribute("data-pslot");
        renderPickupSlots();
      });
    });
  }

  // ---- Submit Checkout ----
  async function submitCheckout(acceptPriceChanges = false) {
    if (state.submitting || !state.cart.length) return;
    showGlobalError("");
    $("co-conflict-box").hidden = true;

    const methods = state.evaluation?.methods || [];
    const selectedMethod = methods.find((m) => m.deliveryMethodId === state.selectedDeliveryMethodId && m.isEligible);

    if (methods.length && !selectedMethod) {
      showGlobalError("لطفاً یک روش ارسال مجاز انتخاب کنید یا محدودیت اقلام/آدرس را برطرف نمایید.");
      return;
    }

    const customerName = state.auth
      ? state.profile?.persianName || state.auth.persianName || state.auth.phoneNumber
      : ($("co-guest-name").value || "").trim();
    const customerPhone = state.auth
      ? state.profile?.phoneNumber || state.auth.phoneNumber
      : toEnglishDigits($("co-guest-phone").value || "").trim();

    if (!customerName || !customerPhone) {
      showGlobalError("لطفاً نام و شماره موبایل خود را وارد کنید یا از طریق کد پیامکی وارد شوید.");
      return;
    }

    if (selectedMethod?.requiresAddress && !state.selectedShippingAddressId) {
      showGlobalError("لطفاً یک آدرس ارسال روی نقشه نشان انتخاب یا ثبت کنید.");
      return;
    }

    let inlineBillingAddress = null;
    if (!state.billingSameAsShipping && !state.selectedBillingAddressId) {
      const billAddr = ($("co-bill-address").value || "").trim();
      if (!billAddr) {
        showGlobalError("لطفاً آدرس صورتحساب را انتخاب یا وارد کنید.");
        return;
      }
      inlineBillingAddress = {
        title: "آدرس صورتحساب",
        recipientName: ($("co-bill-name").value || "").trim() || customerName,
        recipientPhone: toEnglishDigits($("co-bill-phone").value || "").trim() || customerPhone,
        formattedAddress: billAddr,
        plaque: ($("co-bill-plaque").value || "").trim() || null,
        unit: ($("co-bill-unit").value || "").trim() || null,
        postalCode: toEnglishDigits($("co-bill-postal").value || "").trim() || null,
      };
    }

    if (!state.idempotencyKey) {
      state.idempotencyKey = `co-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
    }

    const payload = {
      customerName,
      customerPhone,
      note: ($("co-order-note").value || "").trim() || null,
      items: state.cart.map((l) => ({
        menuItemId: l.menuItemId,
        sizeKey: l.sizeKey || null,
        quantity: Number(l.quantity || 1),
        modifierIds: Array.isArray(l.modifierIds) ? l.modifierIds : [],
        optionIds: Array.isArray(l.optionIds) ? l.optionIds : null,
        customDrink: l.customDrink || null,
        clientLineKey: l.cartKey || l.menuItemId,
      })),
      discountCode: ($("co-discount-code").value || "").trim() || null,
      redeemPoints: Number($("co-redeem-points")?.value || 0) || 0,
      useWallet: Boolean($("co-use-wallet")?.checked),
      personalCup: Boolean($("co-personal-cup")?.checked),
      deliveryAt: state.pickupMode === "schedule" && selectedMethod && !selectedMethod.requiresAddress ? state.selectedDeliverySlot : null,
      expectedLinePrices: state.cart.map((l) => ({
        clientLineKey: l.cartKey || l.menuItemId,
        menuItemId: l.menuItemId,
        sizeKey: l.sizeKey || null,
        unitPrice: Number(l.unitPrice || 0),
      })),
      acceptPriceChanges,
      idempotencyKey: state.idempotencyKey,
      deliveryMethodId: selectedMethod?.deliveryMethodId || null,
      shippingAddressId: selectedMethod?.requiresAddress ? state.selectedShippingAddressId : null,
      billingSameAsShipping: state.billingSameAsShipping,
      billingAddressId: !state.billingSameAsShipping ? state.selectedBillingAddressId : null,
      inlineBillingAddress,
    };

    state.submitting = true;
    const btn = $("co-submit-btn");
    btn.disabled = true;
    btn.textContent = "در حال ثبت سفارش و انتقال به درگاه…";

    try {
      const result = await apiFetch("/orders/checkout", { method: "POST", body: payload });
      // Save tracking code for /track quick lookup and clear cart
      try {
        localStorage.removeItem(CART_KEY);
        const recent = JSON.parse(localStorage.getItem("sugarista_recent_orders") || "[]");
        if (result?.trackingCode && !recent.includes(result.trackingCode)) {
          recent.unshift(result.trackingCode);
          localStorage.setItem("sugarista_recent_orders", JSON.stringify(recent.slice(0, 8)));
        }
      } catch {}

      if (result?.redirectUrl) {
        window.location.href = result.redirectUrl;
        return;
      }
      if (result?.trackingCode) {
        window.location.href = `/track?code=${encodeURIComponent(result.trackingCode)}`;
        return;
      }
      showGlobalSuccess("سفارش شما با موفقیت ثبت شد!");
    } catch (err) {
      state.idempotencyKey = null;
      const conflict = err.payload?.code ? err.payload : err.payload?.extensions?.code ? err.payload.extensions : null;
      if (conflict?.code) {
        renderCheckoutConflict(conflict, err.message);
        if (conflict.code === "delivery_restricted") {
          evaluateDelivery();
        }
      } else {
        showGlobalError(err.message);
      }
    } finally {
      state.submitting = false;
      btn.textContent = "تأیید و انتقال به درگاه پرداخت";
      renderSummary();
    }
  }

  function renderCheckoutConflict(conflict, fallbackMsg) {
    const box = $("co-conflict-box");
    const msg = conflict.message || fallbackMsg;
    let actions = "";
    if (conflict.code === "price_changed") {
      actions = `<button type="button" class="co-btn co-btn--primary co-btn--sm" id="co-accept-price-btn">تأیید قیمت جدید و ادامه</button>`;
    } else if (conflict.code === "item_unavailable" && Array.isArray(conflict.items)) {
      actions = `<button type="button" class="co-btn co-btn--primary co-btn--sm" id="co-remove-unavail-btn">حذف اقلام ناموجود</button>`;
    }
    box.innerHTML = `<strong>${escapeHtml(msg)}</strong>${actions ? `<div class="co-form-actions">${actions}</div>` : ""}`;
    box.hidden = false;

    $("co-accept-price-btn")?.addEventListener("click", () => submitCheckout(true));
    $("co-remove-unavail-btn")?.addEventListener("click", () => {
      const bad = new Set((conflict.items || []).map((i) => i.menuItemId));
      state.cart = state.cart.filter((l) => !bad.has(l.menuItemId));
      saveCart();
      box.hidden = true;
      renderCartVisibility();
      evaluateDelivery();
    });
  }

  // ---- Wire Static Events ----
  function wireEvents() {
    // OTP Send
    $("co-otp-send-btn").addEventListener("click", async () => {
      const phone = toEnglishDigits($("co-otp-phone").value || "").trim();
      const errEl = $("co-otp-error");
      errEl.hidden = true;
      if (!phone) {
        errEl.textContent = "شماره موبایل را وارد کنید.";
        errEl.hidden = false;
        return;
      }
      $("co-otp-send-btn").disabled = true;
      try {
        const res = await apiFetch("/customers/auth/otp/request", { method: "POST", body: { phoneNumber: phone } });
        $("co-otp-step-phone").hidden = true;
        $("co-otp-step-code").hidden = false;
        $("co-otp-sent-msg").textContent = res?.devCode
          ? `کد تایید ارسال شد (حالت تست: ${res.devCode})`
          : `کد تایید ۶ رقمی به شماره ${phone} پیامک شد.`;
        $("co-otp-code").focus();
      } catch (err) {
        errEl.textContent = err.message;
        errEl.hidden = false;
      } finally {
        $("co-otp-send-btn").disabled = false;
      }
    });

    $("co-otp-back-btn").addEventListener("click", () => {
      $("co-otp-step-code").hidden = true;
      $("co-otp-step-phone").hidden = false;
    });

    // OTP Verify
    $("co-otp-verify-btn").addEventListener("click", async () => {
      const phone = toEnglishDigits($("co-otp-phone").value || "").trim();
      const code = toEnglishDigits($("co-otp-code").value || "").trim();
      const persianName = ($("co-otp-name").value || "").trim() || null;
      const errEl = $("co-otp-error");
      errEl.hidden = true;
      if (code.length < 4) {
        errEl.textContent = "کد تایید پیامکی را کامل وارد کنید.";
        errEl.hidden = false;
        return;
      }
      $("co-otp-verify-btn").disabled = true;
      try {
        await apiFetch("/customers/auth/otp/verify", {
          method: "POST",
          body: { phoneNumber: phone, code, persianName },
        });
        await loadAuthAndProfile();
        await evaluateDelivery();
        showGlobalSuccess("با موفقیت وارد حساب کاربری خود شدید.");
      } catch (err) {
        errEl.textContent = err.message;
        errEl.hidden = false;
      } finally {
        $("co-otp-verify-btn").disabled = false;
      }
    });

    // Logout
    $("co-logout-btn").addEventListener("click", async () => {
      try {
        await apiFetch("/customers/auth/logout", { method: "POST" });
      } catch {}
      state.auth = null;
      state.profile = null;
      state.addresses = [];
      state.selectedShippingAddressId = null;
      state.selectedBillingAddressId = null;
      renderAuthSection();
      renderAddresses();
      evaluateDelivery();
    });

    // Profile inline edit
    $("co-edit-profile-btn").addEventListener("click", () => {
      $("co-profile-form").hidden = !$("co-profile-form").hidden;
    });
    $("co-cancel-profile-btn").addEventListener("click", () => {
      $("co-profile-form").hidden = true;
    });
    $("co-profile-form").addEventListener("submit", async (e) => {
      e.preventDefault();
      try {
        state.profile = await apiFetch("/customers/me/profile", {
          method: "PUT",
          body: {
            persianName: $("co-prof-name-input").value.trim(),
            email: $("co-prof-email-input").value.trim() || null,
          },
        });
        $("co-profile-form").hidden = true;
        renderAuthSection();
        showGlobalSuccess("اطلاعات پروفایل شما ذخیره شد.");
      } catch (err) {
        showGlobalError(err.message);
      }
    });

    // Billing toggle
    $("co-billing-same").addEventListener("change", (e) => {
      state.billingSameAsShipping = e.target.checked;
      $("co-billing-panel").hidden = state.billingSameAsShipping;
    });

    // Pickup schedule tabs
    $("co-pickup-asap-btn").addEventListener("click", () => {
      state.pickupMode = "asap";
      state.selectedDeliverySlot = null;
      $("co-pickup-asap-btn").classList.add("is-active");
      $("co-pickup-schedule-btn").classList.remove("is-active");
      $("co-pickup-picker").hidden = true;
    });
    $("co-pickup-schedule-btn").addEventListener("click", () => {
      state.pickupMode = "schedule";
      $("co-pickup-schedule-btn").classList.add("is-active");
      $("co-pickup-asap-btn").classList.remove("is-active");
      $("co-pickup-picker").hidden = false;
    });

    // Address modal open/close
    $("co-add-addr-btn").addEventListener("click", () => openAddressModal(null));
    $("co-addr-modal-close").addEventListener("click", closeAddressModal);
    $("co-addr-cancel-btn").addEventListener("click", closeAddressModal);
    $("co-addr-modal").addEventListener("click", (e) => {
      if (e.target === $("co-addr-modal")) closeAddressModal();
    });
    $("co-addr-zone").addEventListener("change", renderModalZonePills);

    // Map search
    const runMapSearch = async () => {
      const term = ($("co-map-search-input").value || "").trim();
      const resultsEl = $("co-map-search-results");
      if (term.length < 2) {
        resultsEl.hidden = true;
        return;
      }
      try {
        const items = await apiFetch(
          `/locations/search?term=${encodeURIComponent(term)}&lat=${state.modalLat || TEHRAN_DEFAULT[0]}&lng=${state.modalLng || TEHRAN_DEFAULT[1]}`,
        );
        if (!Array.isArray(items) || !items.length) {
          resultsEl.hidden = true;
          return;
        }
        resultsEl.innerHTML = items
          .map(
            (it, idx) =>
              `<li><button type="button" data-sr-idx="${idx}"><strong>${escapeHtml(it.title)}</strong><span>${escapeHtml(it.address || it.neighbourhood || "")}</span></button></li>`,
          )
          .join("");
        resultsEl.hidden = false;
        resultsEl.querySelectorAll("[data-sr-idx]").forEach((btn) => {
          btn.addEventListener("click", () => {
            const picked = items[Number(btn.getAttribute("data-sr-idx"))];
            resultsEl.hidden = true;
            state.mapInstance?.setView([picked.lat, picked.lng], 16);
            setModalCoordinates(picked.lat, picked.lng, true);
          });
        });
      } catch {
        resultsEl.hidden = true;
      }
    };
    $("co-map-search-btn").addEventListener("click", runMapSearch);
    $("co-map-search-input").addEventListener("keydown", (e) => {
      if (e.key === "Enter") {
        e.preventDefault();
        runMapSearch();
      }
    });

    // GPS Locate
    $("co-map-gps-btn").addEventListener("click", () => {
      if (!navigator.geolocation) return;
      navigator.geolocation.getCurrentPosition(
        (pos) => {
          state.mapInstance?.setView([pos.coords.latitude, pos.coords.longitude], 16);
          setModalCoordinates(pos.coords.latitude, pos.coords.longitude, true);
        },
        () => {
          $("co-map-status-badge").textContent = "دسترسی به GPS ممکن نشد — پین را دستی جابه‌جا کنید";
        },
        { enableHighAccuracy: true, timeout: 8000 },
      );
    });

    // Save Address Form
    $("co-addr-form").addEventListener("submit", async (e) => {
      e.preventDefault();
      const errEl = $("co-addr-form-error");
      errEl.hidden = true;
      const saveBtn = $("co-addr-save-btn");
      saveBtn.disabled = true;

      const id = $("co-addr-id").value || "";
      const body = {
        title: $("co-addr-title").value.trim(),
        addressKind: $("co-addr-kind").value,
        recipientName: $("co-addr-recipient").value.trim(),
        recipientPhone: toEnglishDigits($("co-addr-phone").value).trim(),
        province: "تهران",
        city: "تهران",
        tehranZone: $("co-addr-zone").value ? Number($("co-addr-zone").value) : null,
        neighborhood: $("co-addr-neighborhood").value.trim() || null,
        formattedAddress: $("co-addr-formatted").value.trim(),
        plaque: $("co-addr-plaque").value.trim() || null,
        unit: $("co-addr-unit").value.trim() || null,
        postalCode: toEnglishDigits($("co-addr-postal").value).trim() || null,
        notes: $("co-addr-notes").value.trim() || null,
        latitude: state.modalLat,
        longitude: state.modalLng,
        inTrafficZone: state.modalTraffic,
        inOddEvenZone: state.modalOddEven,
        isDefaultShipping: $("co-addr-def-ship").checked,
        isDefaultBilling: $("co-addr-def-bill").checked,
      };

      try {
        const saved = await apiFetch(id ? `/customers/me/addresses/${id}` : "/customers/me/addresses", {
          method: id ? "PUT" : "POST",
          body,
        });
        if (saved?.id && saved.addressKind !== "Billing") {
          state.selectedShippingAddressId = saved.id;
        }
        closeAddressModal();
        await loadAddresses();
        await evaluateDelivery();
        showGlobalSuccess("آدرس شما ذخیره شد و پوشش ارسال به‌روزرسانی گردید.");
      } catch (err) {
        errEl.textContent = err.message;
        errEl.hidden = false;
      } finally {
        saveBtn.disabled = false;
      }
    });

    // Submit Checkout
    $("co-submit-btn").addEventListener("click", () => submitCheckout(false));
  }

  async function bootstrap() {
    initThemeToggle();
    loadCart();
    wireEvents();
    renderCartVisibility();

    // Load public location config & site settings in parallel
    const [locRes, settingsRes] = await Promise.allSettled([
      apiFetch("/locations/public-config"),
      apiFetch("/site-settings"),
    ]);

    if (locRes.status === "fulfilled" && locRes.value) {
      state.locationConfig = locRes.value;
      if (locRes.value.cafeName) $("co-cafe-name").textContent = locRes.value.cafeName;

      // Populate Tehran 22 districts dropdown
      const zoneSel = $("co-addr-zone");
      const districts = Array.isArray(locRes.value.tehranDistricts) ? locRes.value.tehranDistricts : [];
      districts.forEach((d) => {
        const opt = document.createElement("option");
        opt.value = String(d.zone);
        opt.textContent = `${d.name} (${d.regionGroup}) — ${d.sampleNeighborhoods}`;
        zoneSel.appendChild(opt);
      });

      // Populate Cafe pickup card & Neshan/Google Maps navigation links
      if (locRes.value.cafeAddress || locRes.value.neshanNavigationUrl) {
        $("co-cafe-loc-card").hidden = false;
        $("co-cafe-loc-address").textContent = locRes.value.cafeAddress || "کافه شوگریستا";
        if (locRes.value.neshanNavigationUrl) {
          $("co-cafe-neshan-link").href = locRes.value.neshanNavigationUrl;
          $("co-cafe-neshan-link").hidden = false;
        }
        if (locRes.value.googleMapsNavigationUrl) {
          $("co-cafe-gmaps-link").href = locRes.value.googleMapsNavigationUrl;
          $("co-cafe-gmaps-link").hidden = false;
        }
      }
    }

    if (settingsRes.status === "fulfilled" && settingsRes.value) {
      state.siteSettings = settingsRes.value;
    }

    await Promise.all([loadAuthAndProfile(), loadPickupSlots()]);
    if (state.cart.length) {
      await evaluateDelivery();
    }
  }

  document.addEventListener("DOMContentLoaded", bootstrap);
})();
