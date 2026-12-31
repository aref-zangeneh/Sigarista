document.addEventListener("alpine:init", () => {
  const CART_STORAGE_KEY = "sugarista_cart";
  const CART_TOKEN_STORAGE_KEY = "sugarista_cart_token";
  const CART_TRACK_DEBOUNCE_MS = 1200;
  const PROFILE_STORAGE_KEY = "sugarista_profile_phone";
  const NOTES_STORAGE_KEY = "sugarista_order_notes";
  const NOTES_MEMO_STORAGE_KEY = "sugarista_order_notes_memo";

  const DEFAULT_MENU_TOOLTIPS = {
    "menu.header.notes": {
      label: "یادداشت سفارش حضوری",
      text: "سفارش خود و دوستانتان را بدون نیاز به پرداخت آنلاین اینجا یادداشت کنید تا هنگام مراجعه به صندوق راحت اعلام کنید."
    },
    "menu.header.profile": {
      label: "باشگاه مشتریان و پروفایل",
      text: "فقط با وارد کردن شماره موبایل، کارت وفاداری، امتیازها، موجودی کیف پول و تخفیف‌های خود را ببینید."
    },
    "menu.browse.categories": {
      label: "دسته‌بندی‌های منو",
      text: "برای پرش سریع به هر بخش از منو، روی دسته‌بندی دلخواه بزنید."
    },
    "menu.browse.search": {
      label: "جستجوی هوشمند منو",
      text: "نام فارسی یا انگلیسی آیتم، طعم یا ترکیبات (مثل کارامل، اسپرسو، بدون قند) را جستجو کنید."
    },
    "menu.browse.popular": {
      label: "پیشنهادهای سریع",
      text: "محبوب‌ترین آیتم‌های کافه برای انتخاب سریع؛ با لمس هر مورد پنجره افزودن باز می‌شود."
    },
    "menu.browse.addons": {
      label: "افزودنی‌های منو",
      text: "افزودنی‌ها و سیروپ‌های جانبی که می‌توانید در کنار نوشیدنی یا سفارش خود انتخاب کنید."
    },
    "menu.product.builder_badge": {
      label: "محصول قابل سفارشی‌سازی",
      text: "این محصول قابلیت تنظیم دقیق ترکیبات (شات قهوه، نوع شیر، سیروپ و دما) به سلیقه شما را دارد؛ قیمت به‌صورت آنی محاسبه می‌شود."
    },
    "menu.product.note_btn": {
      label: "افزودن به یادداشت حضوری",
      text: "برای سفارش حضوری در کافه: آیتم را با سایز و گزینه‌های دلخواه به «یادداشت سفارش» اضافه کنید تا موقع خواندن در صندوق چیزی از قلم نیفتد."
    },
    "menu.product.add_btn": {
      label: "سفارش آنلاین",
      text: "برای ثبت و پرداخت آنلاین سفارش و دریافت کد پیگیری."
    },
    "menu.modal.sizes": {
      label: "انتخاب اندازه",
      text: "اندازه دلخواه خود را انتخاب کنید؛ قیمت بر اساس سایز به‌روز می‌شود."
    },
    "menu.modal.options": {
      label: "گزینه‌های محصول",
      text: "بخش‌های «اجباری» برای ثبت آیتم ضروری هستند و بخش‌های «دلخواه» به انتخاب شما اضافه می‌شوند."
    },
    "menu.modal.builder": {
      label: "ساخت نوشیدنی سفارشی",
      text: "مقدار هر ترکیب را با اسلایدر یا دکمه‌ها تغییر دهید؛ جمع قیمت در لحظه محاسبه می‌شود."
    },
    "menu.modal.modifiers": {
      label: "تغییرات سفارش",
      text: "تغییرات دلخواه آماده‌سازی برای باریستا را با یک لمس انتخاب کنید."
    },
    "menu.modal.note_person": {
      label: "انتخاب نفر و توضیح",
      text: "مشخص کنید این آیتم برای کدام یک از همراهان شماست (مثلاً نفر ۲) یا چه توضیحی دارد تا در لیست یادداشت تفکیک شود."
    },
    "menu.notes.drawer": {
      label: "یادداشت سفارش حضوری",
      text: "این دفترچه دیجیتال روی گوشی شما ذخیره می‌شود. سفارش خود و دوستانتان را اینجا جمع کنید و هنگام مراجعه به صندوق از روی «نمای صندوق» بخوانید یا نشان دهید."
    },
    "menu.notes.counter_mode": {
      label: "نمای صندوق (تجمیعی)",
      text: "آیتم‌های کاملاً مشابه را با هم جمع می‌کند و با فونت درشت نمایش می‌دهد تا صندوقدار در یک نگاه ببیند. با لمس هر ردیف می‌توانید آن را تیک بزنید."
    },
    "menu.notes.person_filter": {
      label: "تفکیک بر اساس نفرات",
      text: "وقتی برای چند نفر آیتم یادداشت کرده‌اید، با زدن روی نام هر نفر می‌توانید فقط سفارش و جمع سهم همان نفر را ببینید."
    },
    "menu.notes.memo": {
      label: "یادداشت کلی",
      text: "شماره میز یا هر نکته کلی که می‌خواهید به صندوقدار بگویید را اینجا بنویسید."
    },
    "menu.notes.move_to_cart": {
      label: "انتقال به سبد آنلاین",
      text: "اگر تصمیم گرفتید به‌جای مراجعه به صندوق، سفارش را آنلاین پرداخت کنید، همه آیتم‌های یادداشت با یک لمس وارد سبد خرید می‌شوند."
    },
    "menu.notes.copy": {
      label: "کپی متن سفارش",
      text: "متن مرتب‌شده لیست سفارش و جمع قیمت را کپی می‌کند تا در تلگرام یا واتساپ برای دوستانتان بفرستید."
    },
    "menu.checkout.tier_progress": {
      label: "تخفیف پلکانی سبد",
      text: "با رسیدن جمع سبد خرید به سقف مشخص‌شده، تخفیف پلکانی به‌صورت خودکار روی سفارش شما اعمال می‌شود."
    },
    "menu.checkout.split_bill": {
      label: "تسویه جداگانه (تقسیم دنگ)",
      text: "سفارش مشترک میز را بر اساس آیتم، درصد یا مبلغ دلخواه بین دوستان تقسیم کنید تا هر کس سهم خود را جداگانه پرداخت کند."
    },
    "menu.checkout.pickup_time": {
      label: "زمان تحویل حضوری",
      text: "می‌توانید سفارش را برای «در اسرع وقت» یا یک بازه زمانی مشخص از قبل رزرو کنید تا دقیقاً موقع رسیدنتان آماده باشد."
    },
    "menu.checkout.wallet": {
      label: "پرداخت با کیف پول",
      text: "از موجودی کیف پول و کش‌بک‌های قبلی خود برای پرداخت سریع سفارش استفاده کنید."
    },
    "menu.checkout.personal_cup": {
      label: "تخفیف لیوان شخصی",
      text: "اگر ماگ یا لیوان شخصی همراه دارید این گزینه را فعال کنید تا تخفیف حامی محیط‌زیست کسر شود."
    },
    "menu.checkout.subscription": {
      label: "اشتراک ماهانه",
      text: "مشتریان دارای بسته اشتراک فعال می‌توانند سهمیه روزانه خود را روی سفارش اعمال کنند."
    },
    "menu.profile.stamps": {
      label: "کارت وفاداری",
      text: "با هر سفارش پرداخت‌شده یک امتیاز روی کارت وفاداری شما ثبت می‌شود؛ با تکمیل کارت، جایزه تخفیف سفارش بعدی فعال می‌شود."
    },
    "menu.profile.tier": {
      label: "سطح عضویت",
      text: "بر اساس مجموع خریدهای شما، سطح عضویت ارتقا یافته و تخفیف دائمی روی همه سفارش‌ها اعمال می‌شود."
    },
    "menu.profile.wallet": {
      label: "کیف پول و کش‌بک",
      text: "درصدی از مبلغ هر خرید به‌عنوان کش‌بک به کیف پول شما برمی‌گردد و در خریدهای بعدی قابل استفاده است."
    }
  };

  Alpine.data("cafeMenu", () => ({
    apiBaseUrl: window.SUGARISTA_API_BASE_URL || "/api",
    loading: true,
    error: "",
    search: "",
    selectedCategory: "all",
    categories: [],
    items: [],
    addons: [],
    modifiers: [],
    drinkBuilders: [],
    cart: [],
    cartDrawerOpen: false,
    cartView: "cart",
    notes: [],
    notesMemo: "",
    notesDrawerOpen: false,
    notesViewMode: "list",
    notesClearConfirm: false,
    notesCopied: false,
    notesCopyTimer: null,
    selectedNotePerson: "all",
    editingNoteKey: null,
    noteToast: "",
    noteToastTimer: null,
    resolvedTooltips: {},
    activeTip: null,
    tipCloseTimer: null,
    tipHoverTimer: null,
    tipTriggerEl: null,
    tipScrollCleanup: null,
    cartTrackTimer: null,
    cartProgressTimer: null,
    cartTokenValue: null,
    checkoutForm: {
      customerName: "",
      customerPhone: "",
      email: "",
      note: "",
      discountCode: "",
      redeemPoints: "",
      useWallet: false,
      personalCup: false,
      useSubscription: false,
      isSplitBill: false,
      splitBillMode: "ByItem",
      guestCount: 2,
      splitShares: []
    },
    checkoutLoading: false,
    checkoutError: "",
    appliedDiscount: null,
    checkoutWallet: null,
    checkoutWalletLoading: false,
    birthdayDraft: "",
    birthdayShamsiDraft: "",
    birthdaySaving: false,
    orderHistoryOpen: false,
    orderHistoryLoading: false,
    orderHistoryError: "",
    orderHistoryItems: [],
    orderHistoryPage: 1,
    orderHistoryHasMore: false,
    orderHistoryTotalCount: 0,
    orderHistoryTotalPaid: 0,
    orderHistoryTotalSpent: 0,
    orderHistoryStatusFilter: "all",
    expandedOrderIds: {},
    cartProgress: null,
    cartProgressTimer: null,
    pickupSchedule: null,
    pickupLoading: false,
    pickupSelectionActive: false,
    selectedPickupDate: null,
    selectedDeliverySlot: null,
    pickupError: "",
    checkoutConflict: null,
    acceptPriceChanges: false,
    checkoutIdempotencyKey: null,
    orderStatus: null,
    orderStatusLoading: false,
    orderStatusTimer: null,
    actionMessage: "",
    actionError: "",
    cancelConfirmOpen: false,
    rescheduleOpen: false,
    rescheduleDate: null,
    rescheduleSlot: null,
    rescheduleSaving: false,
    rescheduleError: "",
    profileOpen: false,
    profileLoading: false,
    profileError: "",
    profilePhoneInput: "",
    profilePhone: null,
    profile: null,
    // ── ورود موبایلی با کد تایید پیامکی (OTP) ────────────────────────────
    customerSession: null,
    authPopupOpen: false,
    authPhoneInput: "",
    authStep: "phone", // 'phone' | 'otp'
    authOtpPhone: "",
    authOtpCode: "",
    authOtpCooldown: 0,
    authOtpTimer: null,
    authOtpNotice: "",
    authSubmitting: false,
    authPopupError: "",
    flashSale: null,
    flashSaleTimer: null,
    flashSaleRemaining: "",
    addToCartModal: null,
    imageLightbox: null,
    showScrollTop: false,
    stickyScrolled: false,
    scrollListenerBound: false,
    _onWindowScroll: null,
    mockPayment: null,
    splitOrder: null,
    splitMockPayment: null,
    splitLoading: false,
    orderSuccess: null,
    paymentLoading: false,
    settings: {
      browserTitle: "Sugarista Cafe | Digital Menu",
      metaDescription: "منوی دیجیتال کافه شوگریستا",
      eyebrow: "Sugarista Cafe",
      brandTitle: "منوی دیجیتال شوگریستا",
      brandSubtitle: "Mobile-first QR menu for fast in-cafe browsing",
      heroBadgeText: "Scan, choose, then order at the counter",
      heroTitle: "منو را سریع ببینید، دسته را انتخاب کنید و راحت سفارش دهید",
      heroDescription: "",
      heroPrimaryButtonLabel: "شروع مرور منو",
      heroSecondaryButtonLabel: "پرفروش‌ها",
      heroHours: "",
      howToOrderLabel: "How To Order",
      howToOrderTitle: "سفارش در 3 قدم",
      howToOrderStatus: "Fast UX",
      stepOneTitle: "",
      stepOneDescription: "",
      stepTwoTitle: "",
      stepTwoDescription: "",
      stepThreeTitle: "",
      stepThreeDescription: "",
      quickAccessLabel: "Quick Access",
      quickAccessTitle: "مسیر سریع برای انتخاب",
      quickAccessDescription: "",
      popularLabel: "Popular Now",
      popularTitle: "پیشنهادهای سریع برای مهمان‌های جدید",
      popularDescription: "",
      menuLabel: "Browse Menu",
      menuTitle: "منوی کامل",
      menuToolbarHint: "",
      searchPlaceholder: "مثلا: لاته، چیزکیک، کروسان...",
      visitLabel: "Visit Sugarista",
      visitTitle: "اطلاعات کافه",
      visitDescription: "",
      contactPhone: "",
      address: "",
      breakfastHours: "",
      takeawayStatus: "",
      instagramUrl: "",
      footerText: "Sugarista Cafe Digital Menu Theme",
      footerPopularLabel: "پرفروش‌ها",
      footerMenuLabel: "منو",
      footerCallLabel: "تماس",
      isOnlineSalesEnabled: true,
      isOnlineOrderingAvailable: true,
      isBlogEnabled: false,
      onlineSalesNotice: "",
      themeMode: "auto",
      timeZoneId: "Asia/Tehran",
      lightThemeStartHour: 6,
      darkThemeStartHour: 20,
      allowManualThemeOverride: true,
      menuTooltips: {}
    },
    // --- theme (light/dark by café time, manual override persisted) ---
    themePref: null,
    seasonalThemeKey: "default",
    yaldaPomegranateBadgeSvg: `<svg viewBox="0 0 36 36" fill="none" xmlns="http://www.w3.org/2000/svg" aria-hidden="true">
      <defs>
        <radialGradient id="yaldaPomBody" cx="36%" cy="32%" r="68%">
          <stop offset="0%" stop-color="#fb7185"/>
          <stop offset="38%" stop-color="#e11d48"/>
          <stop offset="78%" stop-color="#9f1239"/>
          <stop offset="100%" stop-color="#581224"/>
        </radialGradient>
        <linearGradient id="yaldaPomCrown" x1="12" y1="3" x2="24" y2="11" gradientUnits="userSpaceOnUse">
          <stop offset="0%" stop-color="#fbbf24"/>
          <stop offset="55%" stop-color="#be123c"/>
          <stop offset="100%" stop-color="#881337"/>
        </linearGradient>
      </defs>
      <path d="M21.5 9.2C24.2 6.5 27.6 6.2 29.3 7.8C27.5 10.1 24.4 10.9 21.5 9.2Z" fill="#16a34a" stroke="#14532d" stroke-width="0.9"/>
      <path d="M13.5 9.5L12.2 4.6L15.6 7.1L18 3.6L20.4 7.1L23.8 4.6L22.5 9.5Z" fill="url(#yaldaPomCrown)" stroke="#fde68a" stroke-width="0.7" stroke-linejoin="round"/>
      <path d="M18 9C11.4 9 6.6 13.8 6.6 20.3C6.6 27.2 11.7 32.4 18 32.4C24.3 32.4 29.4 27.2 29.4 20.3C29.4 13.8 24.6 9 18 9Z" fill="url(#yaldaPomBody)" stroke="#fda4af" stroke-width="0.9"/>
      <ellipse cx="13.2" cy="15.8" rx="2.6" ry="4.4" transform="rotate(-24 13.2 15.8)" fill="#fff" fill-opacity="0.24"/>
      <circle cx="21.5" cy="21.6" r="1.45" fill="#fecdd3" fill-opacity="0.9"/>
      <circle cx="18.6" cy="24.2" r="1.35" fill="#fda4af" fill-opacity="0.9"/>
      <circle cx="23.2" cy="24.6" r="1.15" fill="#fde68a" fill-opacity="0.88"/>
      <circle cx="18" cy="32.2" r="1.1" fill="#881337"/>
    </svg>`,

    hasYaldaPomegranateBadge(item) {
      if (this.seasonalThemeKey !== "yalda" || !item) return false;
      return Boolean(
        item.featured ||
        (item.badge && String(item.badge).trim()) ||
        this.isBundleItem(item) ||
        this.discountPercent(item) > 0
      );
    },
    seasonalRibbonText: "",
    seasonalCrestLabel: "",
    seasonalPrimarySvg: "",
    seasonalSecondarySvg: "",
    seasonalOrnamentSvg: "",
    seasonalParticlesEnabled: true,
    seasonalParticles: [],
    themeTimer: null,
    themeIsDark: false,
    // --- search box typewriter placeholder ---
    placeholderText: "مثلا: لاته، چیزکیک، کروسان...",
    searchTypeTimer: null,
    searchUserTyping: false,
    async init() {
      window.SugaristaDigits?.installThemePersianDigits();
      this.initShamsiDatePickers();
      this.syncMenuTooltips();
      this.loadThemePref();
      this.applyTheme();
      this.bindPageScrollListener();
      this.loadCart();
      this.loadNotes();
      this.restoreProfilePhone();
      this.initCustomerAuth(); // جلسهٔ لاگین موبایلی: تا بدون تایپ شماره، حساب فعال بماند
      this.handleRouteState();
      this.loading = true;
      this.error = "";

      try {
        const [menuResponse, settingsResponse] = await Promise.all([
          fetch(`${this.apiBaseUrl}/menu`),
          fetch(`${this.apiBaseUrl}/site-settings`)
        ]);

        if (!menuResponse.ok || !settingsResponse.ok) {
          throw new Error("خطا در دریافت اطلاعات منو از سرور.");
        }

        const menuData = await menuResponse.json();
        const settingsData = await settingsResponse.json();

        this.categories = menuData.categories.map((category) => ({
          id: category.slug,
          label: category.label,
          imageUrl: this.absoluteImageUrl(category.imageUrl),
          order: category.displayOrder
        }));
        const categoryImageBySlug = Object.fromEntries(
          this.categories
            .filter((category) => Boolean(category.imageUrl))
            .map((category) => [category.id, category.imageUrl])
        );
        this.items = menuData.items.map((item) => {
          const ownImageUrl = this.absoluteImageUrl(item.imageUrl);
          const categoryFallbackUrl = categoryImageBySlug[item.category] || "";
          return {
            ...item,
            imageUrl: ownImageUrl || categoryFallbackUrl,
            isCategoryFallbackImage: !ownImageUrl && Boolean(categoryFallbackUrl),
            tags: item.tags || [],
            allergens: item.allergens || [],
            variants: item.variants || [],
            galleryImageUrls: (item.galleryImageUrls || [])
              .map((url) => this.absoluteImageUrl(url))
              .filter(Boolean)
          };
        });
        this.addons = (menuData.addons || []).map((addon) => ({
          ...addon,
          tags: addon.tags || []
        }));
        this.modifiers = menuData.modifiers || [];
        // Empty when the admin has switched the whole feature off — the theme
        // then renders no customisation controls at all.
        this.drinkBuilders = menuData.drinkBuilders || [];
        this.settings = { ...this.settings, ...settingsData };
        this.syncBlogRssLink();
        this.syncMenuTooltips();
        this.applyPageMetadata();
        this.setupTheme();
        this.applySeasonalTheme();
        this.initSearchTypewriter();
        await this.loadSplitOrderFromRoute();
        this.flashSale = menuData.flashSale || null;
        if (this.flashSale) {
          this.startFlashSaleCountdown();
        }
        if (this.cart.length) {
          this.refreshCartProgress();
        }
        await this.loadPickupSchedule();
      } catch (error) {
        this.error = error.message || "دریافت اطلاعات با خطا مواجه شد.";
      } finally {
        this.loading = false;
      }
    },
    /* ── theme: light/dark by café local time, manual override persisted ── */
    setupTheme() {
      this.loadThemePref();

      if (this.settings.allowManualThemeOverride === false && this.themePref?.mode === "manual") {
        // The café has disabled manual overrides — clear any stale preference.
        this.themePref = null;
        try { localStorage.removeItem("sugarista_theme_pref"); } catch {}
      }

      this.applyTheme();
      this.startThemeClock();
    },
    applySeasonalTheme() {
      // Bespoke, fine-line artisan vector badges & ornaments (zero emojis/stickers)
      const SVG = {
        pomegranate: `<svg viewBox="0 0 28 28" width="20" height="20" fill="none" xmlns="http://www.w3.org/2000/svg"><path d="M11 6.2 12.4 3.5l1.6 1.7 1.6-1.7 1.4 2.7" stroke="#fbbf24" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/><path d="M14 6.5c5.2 0 8.8 3.9 8.8 9.2 0 5-3.8 8.8-8.8 8.8s-8.8-3.8-8.8-8.8c0-5.3 3.6-9.2 8.8-9.2Z" fill="#9f1239" stroke="#fda4af" stroke-width="1.3"/><path d="M14 9.6c-2.6 1.1-4.3 3.5-4.3 6.2 0 2.5 1.8 4.4 4.3 4.4" stroke="#fbbf24" stroke-width="1.15" stroke-linecap="round" opacity="0.85"/><circle cx="14.5" cy="13.2" r="1.15" fill="#fecdd3"/><circle cx="17.2" cy="15.1" r="1.05" fill="#fbbf24"/><circle cx="15.2" cy="17.6" r="1.15" fill="#fecdd3"/><circle cx="12.5" cy="15.5" r="0.95" fill="#fda4af"/></svg>`,
        watermelon: `<svg viewBox="0 0 28 28" width="20" height="20" fill="none" xmlns="http://www.w3.org/2000/svg"><path d="M4.5 16.8A11.5 11.5 0 0 0 23.5 16.8L14 7.3 4.5 16.8Z" fill="#be123c"/><path d="M3.2 17.5A12.8 12.8 0 0 0 24.8 17.5" stroke="#15803d" stroke-width="2.6" stroke-linecap="round"/><path d="M4.6 16.5A11.2 11.2 0 0 0 23.4 16.5" stroke="#fef2f2" stroke-width="1.1" stroke-linecap="round" opacity="0.9"/><ellipse cx="11.4" cy="14.2" rx="0.7" ry="1.1" transform="rotate(-18 11.4 14.2)" fill="#1c1917"/><ellipse cx="14" cy="12.5" rx="0.7" ry="1.1" fill="#1c1917"/><ellipse cx="16.6" cy="14.2" rx="0.7" ry="1.1" transform="rotate(18 16.6 14.2)" fill="#1c1917"/><ellipse cx="14" cy="16.1" rx="0.65" ry="1" fill="#1c1917"/></svg>`,
        sabzeh: `<svg viewBox="0 0 28 28" width="20" height="20" fill="none" xmlns="http://www.w3.org/2000/svg"><path d="M7.5 22.5h13l-1.4-4.2H8.9l-1.4 4.2Z" fill="#0f766e" stroke="#99f6e4" stroke-width="1.1" stroke-linejoin="round"/><path d="M10.5 18.2C9.5 13.5 8 10 6.5 7.5M12.7 18.2C12.3 12.8 11.8 8.8 11.2 5.2M14.8 18.2c.2-5.4.9-9.5 1.9-12.7M17 18.2c1-4.4 2.4-7.8 4.2-10.2" stroke="#4ade80" stroke-width="1.55" stroke-linecap="round"/><path d="M8.7 15.6c3.2 1 7.4 1 10.6 0" stroke="#fbbf24" stroke-width="1.6" stroke-linecap="round"/><circle cx="14" cy="16.3" r="1.4" fill="#fbbf24"/></svg>`,
        blossom: `<svg viewBox="0 0 28 28" width="20" height="20" fill="none" xmlns="http://www.w3.org/2000/svg"><g transform="translate(14 14)"><path d="M0-2.5C-2.4-6.2-1.8-10 0-10.5c1.8.5 2.4 4.3 0 8Z" fill="#fbcfe8" stroke="#f472b6" stroke-width="0.9"/><path d="M0-2.5C-2.4-6.2-1.8-10 0-10.5c1.8.5 2.4 4.3 0 8Z" fill="#fbcfe8" stroke="#f472b6" stroke-width="0.9" transform="rotate(72)"/><path d="M0-2.5C-2.4-6.2-1.8-10 0-10.5c1.8.5 2.4 4.3 0 8Z" fill="#fbcfe8" stroke="#f472b6" stroke-width="0.9" transform="rotate(144)"/><path d="M0-2.5C-2.4-6.2-1.8-10 0-10.5c1.8.5 2.4 4.3 0 8Z" fill="#fbcfe8" stroke="#f472b6" stroke-width="0.9" transform="rotate(216)"/><path d="M0-2.5C-2.4-6.2-1.8-10 0-10.5c1.8.5 2.4 4.3 0 8Z" fill="#fbcfe8" stroke="#f472b6" stroke-width="0.9" transform="rotate(288)"/><circle cx="0" cy="0" r="2.3" fill="#fbbf24"/></g></svg>`,
        pine: `<svg viewBox="0 0 28 28" width="20" height="20" fill="none" xmlns="http://www.w3.org/2000/svg"><path d="M14 4.5 9.2 11h2.4L7.4 17h3.2L6.5 22h15l-4.1-5h3.2l-4.2-6h2.4L14 4.5Z" fill="#166534" stroke="#86efac" stroke-width="1.2" stroke-linejoin="round"/><path d="M14 22v2.8" stroke="#fbbf24" stroke-width="1.8" stroke-linecap="round"/><circle cx="14" cy="4" r="1.6" fill="#fbbf24"/></svg>`,
        snowflake: `<svg viewBox="0 0 28 28" width="19" height="19" fill="none" xmlns="http://www.w3.org/2000/svg"><g stroke="#e0f2fe" stroke-width="1.45" stroke-linecap="round"><path d="M14 4v20M5.3 9l17.4 10M22.7 9 5.3 19"/><path d="M11.8 6.4 14 8.4l2.2-2M11.8 21.6 14 19.6l2.2 2"/></g><circle cx="14" cy="14" r="2" fill="#fbbf24"/></svg>`,
        heartLine: `<svg viewBox="0 0 28 28" width="19" height="19" fill="none" xmlns="http://www.w3.org/2000/svg"><path d="M14 22.8s-8-4.9-8-10.6C6 8.8 8.5 6.5 11.2 6.5c1.6 0 2.8.9 2.8 2.1 0-1.2 1.2-2.1 2.8-2.1 2.7 0 5.2 2.3 5.2 5.7 0 5.7-8 10.6-8 10.6Z" fill="rgba(251,113,133,0.28)" stroke="#fecdd3" stroke-width="1.5" stroke-linejoin="round"/></svg>`,
        roseStem: `<svg viewBox="0 0 28 28" width="19" height="19" fill="none" xmlns="http://www.w3.org/2000/svg"><circle cx="14" cy="10.2" r="4.8" fill="rgba(225,29,72,0.35)" stroke="#fda4af" stroke-width="1.4"/><path d="M12.2 10.2c0-1.3 1.2-2.2 2.3-1.7 1 .4 1.2 1.9.1 2.6-1 .6-2.8.1-3-1.4" stroke="#fef2f2" stroke-width="1.2" stroke-linecap="round"/><path d="M14 15v8.5M14 19c-2.6-.2-4.3-1.4-4.8-3.1 2-.2 3.8.7 4.8 3.1Z" stroke="#86efac" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round"/></svg>`,
        // Delicate winter snowflakes for Yalda & Christmas
        pSnowSoft: `<svg viewBox="0 0 16 16" width="12" height="12" fill="none" xmlns="http://www.w3.org/2000/svg"><circle cx="8" cy="8" r="4.2" fill="currentColor" opacity="0.85"/></svg>`,
        pSnowCrystal: `<svg viewBox="0 0 20 20" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.35" stroke-linecap="round"><path d="M10 2v16M3.1 6l13.8 8M16.9 6 3.1 14"/><path d="M8.1 4.2 10 6l1.9-1.8M8.1 15.8 10 14l1.9 1.8M4.6 9.1 6.7 8.1l-.4-2.3M15.4 10.9l-2.1 1 .4 2.3"/></svg>`,
        pPetal: `<svg viewBox="0 0 16 16" width="13" height="13"><path d="M8 2c3.2 1.6 5.2 4.6 4.2 7.8-.9 2.7-3.4 4.2-4.2 4.2s-3.3-1.5-4.2-4.2C2.8 6.6 4.8 3.6 8 2Z" fill="currentColor" opacity="0.85"/></svg>`,
        pLeaf: `<svg viewBox="0 0 16 16" width="12" height="12"><path d="M3 13C3 6.5 7.5 3 13 3c0 5.5-3.5 10-10 10Z" fill="#10b981" opacity="0.72"/></svg>`,
        pSnow: `<svg viewBox="0 0 16 16" width="12" height="12" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"><path d="M8 1.5v13M2.4 4.8l11.2 6.4M13.6 4.8 2.4 11.2"/></svg>`,
        // Larger, natural winter snowflakes for Christmas (layered crystal + soft snow puff)
        pSnowCrystalLg: `<svg viewBox="0 0 28 28" width="26" height="26" fill="none" stroke="currentColor" stroke-width="1.45" stroke-linecap="round" xmlns="http://www.w3.org/2000/svg"><path d="M14 2v24M3.6 8l20.8 12M24.4 8 3.6 20"/><path d="M11.2 4.8 14 7.5l2.8-2.7M11.2 23.2 14 20.5l2.8 2.7M6.3 12.1 9.8 11.4 8.9 7.8M21.7 15.9l-3.5.7.9 3.6M19.1 7.8l-.9 3.6 3.5.7M8.9 20.2l.9-3.6-3.5-.7"/><circle cx="14" cy="14" r="2.2" fill="currentColor" opacity="0.55"/></svg>`,
        pSnowCrystalMd: `<svg viewBox="0 0 24 24" width="21" height="21" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" xmlns="http://www.w3.org/2000/svg"><path d="M12 2.5v19M3.8 7.2l16.4 9.6M20.2 7.2 3.8 16.8"/><path d="M9.6 5.2 12 7.4l2.4-2.2M9.6 18.8 12 16.6l2.4 2.2M5.7 10.7l3-.6-.6-3M18.3 13.3l-3 .6.6 3"/></svg>`,
        pSnowFluff: `<svg viewBox="0 0 20 20" width="16" height="16" xmlns="http://www.w3.org/2000/svg"><defs><radialGradient id="sf" cx="50%" cy="50%" r="50%"><stop offset="0%" stop-color="currentColor" stop-opacity="0.95"/><stop offset="55%" stop-color="currentColor" stop-opacity="0.55"/><stop offset="100%" stop-color="currentColor" stop-opacity="0"/></radialGradient></defs><circle cx="10" cy="10" r="8.5" fill="url(#sf)"/></svg>`,
        pHeart: `<svg viewBox="0 0 16 16" width="12" height="12" fill="none" stroke="currentColor" stroke-width="1.4"><path d="M8 13.4S2.5 9.9 2.5 6.1C2.5 4 4.1 2.5 5.9 2.5c1.1 0 2.1.6 2.1 1.5 0-.9 1-1.5 2.1-1.5 1.8 0 3.4 1.5 3.4 3.6 0 3.8-5.5 7.3-5.5 7.3Z"/></svg>`,
        // Subtle luxury header corner watermarks
        yaldaOrnament: `<svg viewBox="0 0 180 120" width="180" height="120" fill="none" xmlns="http://www.w3.org/2000/svg"><path d="M18 98c24-28 52-42 94-44" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/><path d="M74 26l4-7 4.5 5 4.5-5 4 7" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/><circle cx="82.5" cy="52" r="24" stroke="currentColor" stroke-width="1.6"/><circle cx="76" cy="48" r="2.2" fill="currentColor"/><circle cx="84" cy="44" r="2" fill="currentColor"/><circle cx="89" cy="53" r="2.2" fill="currentColor"/><circle cx="80" cy="58" r="2" fill="currentColor"/><path d="M116 86A28 28 0 0 0 166 86L141 61 116 86Z" stroke="currentColor" stroke-width="1.6" stroke-linejoin="round"/><path d="M112 89A32 32 0 0 0 170 89" stroke="currentColor" stroke-width="2.2" stroke-linecap="round"/><circle cx="136" cy="79" r="1.5" fill="currentColor"/><circle cx="144" cy="75" r="1.5" fill="currentColor"/><circle cx="148" cy="82" r="1.5" fill="currentColor"/></svg>`,
        nowruzOrnament: `<svg viewBox="0 0 180 120" width="180" height="120" fill="none" xmlns="http://www.w3.org/2000/svg"><path d="M22 100c34-34 78-54 134-60" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/><g transform="translate(82 54)"><circle cx="0" cy="-10" r="6" stroke="currentColor" stroke-width="1.3"/><circle cx="9.5" cy="-3" r="6" stroke="currentColor" stroke-width="1.3"/><circle cx="6" cy="8" r="6" stroke="currentColor" stroke-width="1.3"/><circle cx="-6" cy="8" r="6" stroke="currentColor" stroke-width="1.3"/><circle cx="-9.5" cy="-3" r="6" stroke="currentColor" stroke-width="1.3"/><circle cx="0" cy="0" r="3" fill="currentColor"/></g><g transform="translate(132 38) scale(0.75)"><circle cx="0" cy="-10" r="6" stroke="currentColor" stroke-width="1.4"/><circle cx="9.5" cy="-3" r="6" stroke="currentColor" stroke-width="1.4"/><circle cx="6" cy="8" r="6" stroke="currentColor" stroke-width="1.4"/><circle cx="-6" cy="8" r="6" stroke="currentColor" stroke-width="1.4"/><circle cx="-9.5" cy="-3" r="6" stroke="currentColor" stroke-width="1.4"/><circle cx="0" cy="0" r="3" fill="currentColor"/></g><path d="M36 96c-3-16-8-28-14-36M44 96c-1-18-3-32-6-42M52 96c1-17 4-30 9-39M60 96c4-14 9-24 15-31" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"/><path d="M32 82c11 4 22 4 33 0" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/></svg>`,
        christmasOrnament: `<svg viewBox="0 0 180 120" width="180" height="120" fill="none" xmlns="http://www.w3.org/2000/svg"><path d="M128 18v72M97 36l62 36M159 36 97 72" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"/><circle cx="128" cy="54" r="8" stroke="currentColor" stroke-width="1.5"/><path d="M62 28 44 54h10L38 78h13L36 98h52L73 78h13L70 54h10L62 28Z" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round"/></svg>`,
        valentineOrnament: `<svg viewBox="0 0 180 120" width="180" height="120" fill="none" xmlns="http://www.w3.org/2000/svg"><path d="M116 94S74 68 74 39c0-15 11-26 24-26 9 0 15 5 18 11 3-6 9-11 18-11 13 0 24 11 24 26 0 29-42 55-42 55Z" stroke="currentColor" stroke-width="1.6" stroke-linejoin="round"/><path d="M52 96S32 83 32 69c0-7 5-12 11-12 4 0 7 2 9 5 2-3 5-5 9-5 6 0 11 5 11 12 0 14-20 27-20 27Z" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round"/></svg>`,
      };

      const presets = {
        yalda: {
          crestLabel: "ویژه شب یلدا",
          defaultText: "یلداتون مبارک؛ بلندترین شب سال با عطر قهوه و شیرینی‌های تازه شوگریستا",
          primarySvg: SVG.pomegranate,
          secondarySvg: SVG.watermelon,
          ornamentSvg: SVG.yaldaOrnament,
          particleSvgs: [SVG.pSnowCrystal, SVG.pSnowSoft, SVG.pSnowSoft],
          count: 10,
          hasYaldaArils: true,
        },
        nowruz: {
          crestLabel: "ویژه بهار و نوروز",
          defaultText: "نوروزتان پیروز؛ سالی سرشار از طراوت بهار، لبخند و قهوه‌های ناب در شوگریستا",
          primarySvg: SVG.sabzeh,
          secondarySvg: SVG.blossom,
          ornamentSvg: SVG.nowruzOrnament,
          particleSvgs: [SVG.pPetal, SVG.pLeaf],
          count: 11,
        },
        christmas: {
          crestLabel: "ویژه کریسمس و سال نو",
          defaultText: "کریسمس و سال نو میلادی مبارک؛ لحظه‌های گرم زمستانی در کافه شوگریستا",
          primarySvg: SVG.pine,
          secondarySvg: SVG.snowflake,
          ornamentSvg: SVG.christmasOrnament,
          particleSvgs: [SVG.pSnowCrystalLg, SVG.pSnowCrystalMd, SVG.pSnowFluff, SVG.pSnowCrystalMd, SVG.pSnowFluff],
          count: 18,
        },
        valentine: {
          crestLabel: "ویژه روز عشق",
          defaultText: "روز عشق مبارک؛ طعم شیرین لحظه‌های دونفره در کافه شوگریستا",
          primarySvg: SVG.heartLine,
          secondarySvg: SVG.roseStem,
          ornamentSvg: SVG.valentineOrnament,
          particleSvgs: [SVG.pHeart],
          count: 10,
        },
      };

      const key = String(this.settings.activeSeasonalThemeKey || "default").toLowerCase();
      const preset = presets[key];

      if (!preset) {
        this.seasonalThemeKey = "default";
        this.seasonalRibbonText = "";
        this.seasonalCrestLabel = "";
        this.seasonalPrimarySvg = "";
        this.seasonalSecondarySvg = "";
        this.seasonalOrnamentSvg = "";
        this.seasonalParticles = [];
        this.stopYaldaArilPhysics();
        delete document.documentElement.dataset.seasonalTheme;
        return;
      }

      this.seasonalThemeKey = key;
      this.seasonalCrestLabel = preset.crestLabel;
      this.seasonalPrimarySvg = preset.primarySvg;
      this.seasonalSecondarySvg = preset.secondarySvg;
      this.seasonalOrnamentSvg = preset.ornamentSvg;
      this.seasonalRibbonText = (this.settings.seasonalThemeBannerText || "").trim() || preset.defaultText;
      this.seasonalParticlesEnabled = this.settings.seasonalThemeParticlesEnabled !== false;
      document.documentElement.dataset.seasonalTheme = key;

      if (!this.seasonalParticlesEnabled) {
        this.seasonalParticles = [];
        this.stopYaldaArilPhysics();
        return;
      }

      if (preset.hasYaldaArils) {
        // Defer aril physics until AFTER menu items have painted so initial load stays instant
        if (!this._yaldaArilCtrl && !this._yaldaArilBootTimer) {
          const boot = () => {
            this._yaldaArilBootTimer = null;
            if (this.seasonalThemeKey === "yalda" && this.seasonalParticlesEnabled) {
              this.startYaldaArilPhysics();
            }
          };
          this._yaldaArilBootTimer = setTimeout(boot, 550);
        }
      } else {
        this.stopYaldaArilPhysics();
      }

      // Deterministic lightweight CSS-only vector particles (continuous animated snow / petals / hearts)
      this.seasonalParticles = Array.from({ length: preset.count }, (_, idx) => {
        const left = ((idx * 17 + 5) % 94) + 3;
        const delay = ((idx * 0.95) % 10).toFixed(2);
        const duration = (8.5 + (idx % 5) * 2.1).toFixed(1);
        const opacity = (0.42 + (idx % 4) * 0.14).toFixed(2);
        const sway = (idx % 2 === 0 ? 1 : -1) * (16 + (idx % 4) * 8);
        const size = key === "yalda" ? (idx % 3 === 0 ? 15 : 8 + (idx % 5)) : 12;
        const top = 6 + ((idx * 13) % 34);
        return {
          id: `${key}-${idx}`,
          svg: preset.particleSvgs[idx % preset.particleSvgs.length],
          style: `left:${left}%;width:${size}px;height:${size}px;--sp-top:${top}%;--sp-opacity:${opacity};--sp-sway:${sway}px;animation-delay:${delay}s;animation-duration:${duration}s;`,
        };
      });
    },
    stopYaldaArilPhysics() {
      if (this._yaldaArilBootTimer) {
        clearTimeout(this._yaldaArilBootTimer);
        this._yaldaArilBootTimer = null;
      }
      if (this._yaldaArilCtrl) {
        this._yaldaArilCtrl.destroy();
        this._yaldaArilCtrl = null;
      }
    },
    /**
     * Real photographic pomegranate arils (6 tiny ~2KB WebP cutouts):
     * - Deferred after menu paint so product cards render at full native speed
     * - Falls dynamically ONCE on page load and collects along the bottom edge
     * - Reacts with silky 60fps spring-inertia & rolling physics as the user scrolls
     * - Auto-sleeps rAF loop when idle (0% CPU) and cleans up on theme change
     */
    startYaldaArilPhysics() {
      if (typeof window === "undefined" || typeof document === "undefined") return;
      if (this._yaldaArilCtrl) return; // strictly once per page load
      if (window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;

      const ARIL_SRCS = [
        "assets/images/yalda/aril-1.webp",
        "assets/images/yalda/aril-2.webp",
        "assets/images/yalda/aril-3.webp",
        "assets/images/yalda/aril-4.webp",
        "assets/images/yalda/aril-5.webp",
        "assets/images/yalda/aril-6.webp",
      ];

      const layer = document.createElement("div");
      layer.className = "yalda-arils-layer";
      layer.setAttribute("aria-hidden", "true");
      document.body.appendChild(layer);

      let vw = window.innerWidth;
      let vh = window.innerHeight;
      const isMobile = vw < 640;
      const count = isMobile ? 10 : 14;

      const arils = [];
      for (let i = 0; i < count; i++) {
        const img = document.createElement("img");
        img.src = ARIL_SRCS[i % ARIL_SRCS.length];
        img.alt = "";
        img.decoding = "async";
        img.loading = "lazy";
        if ("fetchPriority" in img) img.fetchPriority = "low";
        img.className = "yalda-aril-sprite";

        const size = isMobile ? 18 + (i % 5) * 2.5 : 22 + (i % 5) * 3;
        img.style.width = `${size}px`;
        img.style.height = "auto";
        layer.appendChild(img);

        // Spread organically across full width so they form a natural bottom border pile
        const lane = (i + 0.5) / count;
        const jitterX = (((i * 29) % 11) - 5) * 0.008;
        const xRatio = Math.min(0.95, Math.max(0.03, lane + jitterX));
        const bottomOffset = 4 + (i % 4) * 7 + ((i * 7) % 9);

        arils.push({
          el: img,
          size,
          xRatio,
          x: xRatio * vw,
          vx: ((i % 2 === 0 ? 1 : -1) * (12 + (i % 4) * 7)),
          // Staggered start heights above viewport for a lush cascade wave
          y: -size - 30 - i * (isMobile ? 22 : 18) - ((i * 41) % 70),
          vy: 60 + (i % 4) * 35,
          gravity: 1180 + (i % 5) * 140,
          bottomOffset,
          restY: vh - size - bottomOffset,
          rot: ((i * 53) % 360),
          vRot: (i % 2 === 0 ? 1 : -1) * (110 + (i % 5) * 38),
          settled: false,
          bounces: 0,
          // Per-aril scroll inertia & playful rolling personality
          scrollOffsetY: 0,
          scrollVelY: 0,
          scrollOffsetX: 0,
          scrollStiffness: 0.085 + (i % 5) * 0.016,
          scrollDamping: 0.8 + (i % 4) * 0.025,
          scrollSensitivity: 0.52 + (i % 5) * 0.11,
          rollDir: i % 2 === 0 ? 1 : -1,
        });
      }

      let lastScrollY = window.scrollY || 0;
      let rafId = 0;
      let lastTs = 0;
      let destroyed = false;

      const wake = () => {
        if (destroyed || rafId) return;
        lastTs = performance.now();
        rafId = requestAnimationFrame(tick);
      };

      const onScroll = () => {
        const curY = window.scrollY || 0;
        const delta = curY - lastScrollY;
        lastScrollY = curY;
        if (Math.abs(delta) < 0.2) return;

        // Clamp extreme wheel/touch jumps for buttery smoothness
        const clamped = Math.max(-140, Math.min(140, delta));
        for (let i = 0; i < arils.length; i++) {
          const a = arils[i];
          if (!a.settled) continue;
          // Push arils smoothly downward as user scrolls down (or gently lift when scrolling up)
          a.scrollVelY += clamped * a.scrollSensitivity * 0.28;
          a.scrollOffsetX += clamped * a.rollDir * 0.06;
          a.scrollOffsetX = Math.max(-22, Math.min(22, a.scrollOffsetX));
          a.rot += clamped * a.rollDir * 0.42;
        }
        wake();
      };

      const onResize = () => {
        vw = window.innerWidth;
        vh = window.innerHeight;
        for (let i = 0; i < arils.length; i++) {
          const a = arils[i];
          a.x = a.xRatio * vw;
          a.restY = vh - a.size - a.bottomOffset;
          if (a.settled) a.y = a.restY;
        }
        wake();
      };

      const tick = (now) => {
        rafId = 0;
        if (destroyed) return;
        const dt = Math.min(0.04, Math.max(0.008, (now - lastTs) / 1000));
        lastTs = now;

        let anyMoving = false;

        for (let i = 0; i < arils.length; i++) {
          const a = arils[i];

          if (!a.settled) {
            anyMoving = true;
            a.vy += a.gravity * dt;
            a.y += a.vy * dt;
            a.x += a.vx * dt;
            a.vx *= 0.992;
            a.rot += a.vRot * dt;

            if (a.x < 6) {
              a.x = 6;
              a.vx = Math.abs(a.vx) * 0.5;
            } else if (a.x > vw - a.size - 6) {
              a.x = vw - a.size - 6;
              a.vx = -Math.abs(a.vx) * 0.5;
            }

            if (a.y >= a.restY) {
              a.y = a.restY;
              if (a.bounces < 2 && Math.abs(a.vy) > 95) {
                a.vy = -a.vy * (0.26 - a.bounces * 0.06);
                a.vx *= 0.65;
                a.vRot *= 0.45;
                a.bounces += 1;
              } else {
                a.vy = 0;
                a.vx = 0;
                a.vRot = 0;
                a.settled = true;
                a.xRatio = a.x / Math.max(1, vw);
              }
            }

            a.el.style.transform = `translate3d(${a.x.toFixed(1)}px, ${a.y.toFixed(1)}px, 0) rotate(${a.rot.toFixed(1)}deg)`;
          } else {
            // Smooth spring-inertia glide & settle as the user scrolls
            const springForce = -a.scrollOffsetY * a.scrollStiffness;
            a.scrollVelY = (a.scrollVelY + springForce) * a.scrollDamping;
            a.scrollOffsetY += a.scrollVelY;
            // Clamp vertical travel so arils glide gracefully near the bottom edge
            a.scrollOffsetY = Math.max(-52, Math.min(34, a.scrollOffsetY));
            a.scrollOffsetX *= 0.94;

            if (
              Math.abs(a.scrollVelY) > 0.06 ||
              Math.abs(a.scrollOffsetY) > 0.15 ||
              Math.abs(a.scrollOffsetX) > 0.15
            ) {
              anyMoving = true;
            } else {
              a.scrollVelY = 0;
              a.scrollOffsetY = 0;
              a.scrollOffsetX = 0;
            }

            const renderX = a.x + a.scrollOffsetX;
            const renderY = a.restY + a.scrollOffsetY;
            a.el.style.transform = `translate3d(${renderX.toFixed(1)}px, ${renderY.toFixed(1)}px, 0) rotate(${a.rot.toFixed(1)}deg)`;
          }
        }

        if (anyMoving) {
          rafId = requestAnimationFrame(tick);
        }
      };

      window.addEventListener("scroll", onScroll, { passive: true });
      window.addEventListener("resize", onResize, { passive: true });
      wake();

      this._yaldaArilCtrl = {
        destroy() {
          destroyed = true;
          if (rafId) cancelAnimationFrame(rafId);
          window.removeEventListener("scroll", onScroll);
          window.removeEventListener("resize", onResize);
          layer.remove();
        },
      };
    },
    loadThemePref() {
      try {
        const raw = JSON.parse(localStorage.getItem("sugarista_theme_pref") || "null");
        if (raw && (raw.mode === "manual" || raw.mode === "auto")) {
          this.themePref = raw;
        }
      } catch {
        this.themePref = null;
      }
    },
    /** Cafe-local hour (0-23) resolved through the configured IANA time zone. */
    cafeLocalHour() {
      const timeZone = this.settings.timeZoneId || "Asia/Tehran";
      try {
        const formatted = new Intl.DateTimeFormat("en-US", {
          timeZone,
          hour: "numeric",
          hourCycle: "h23"
        }).format(new Date());
        return Number.parseInt(formatted, 10);
      } catch {
        // Unknown time zone id — fall back to the visitor's own clock.
        return new Date().getHours();
      }
    },
    scheduledTheme() {
      const hour = this.cafeLocalHour();
      const lightStart = Number(this.settings.lightThemeStartHour ?? 6);
      const darkStart = Number(this.settings.darkThemeStartHour ?? 20);

      if (lightStart === darkStart) return "light";

      const finalTheme = (hour >= darkStart || hour < lightStart) ? "dark" : "light";
      return finalTheme;
    },
    /** Resolves what theme should be active right now, and applies it live. */
    applyTheme() {
      let next;
      if (this.themePref?.mode === "manual" && (this.themePref.value === "light" || this.themePref.value === "dark")) {
        next = this.themePref.value;
      } else if (this.settings.themeMode === "light") {
        next = "light";
      } else if (this.settings.themeMode === "dark") {
        next = "dark";
      } else {
        next = this.scheduledTheme();
      }

      const root = document.documentElement;
      if (root.dataset.theme !== next) {
        // Attribute swap only — CSS variables transition, no reload, no flash.
        root.dataset.theme = next;
        root.dataset.bsTheme = next;
        root.style.colorScheme = next;
      } else {
        root.dataset.bsTheme = next;
        root.style.colorScheme = next;
      }
      const metaTheme = document.querySelector('meta[name="theme-color"]');
      if (metaTheme) {
        metaTheme.setAttribute("content", next === "dark" ? "#0C344F" : "#FEFDF1");
      }
      this.themeIsDark = next === "dark";
      this.$nextTick?.();
    },
    toggleTheme() {
      const root = document.documentElement;
      const current = root.dataset.theme === "dark" ? "dark" : "light";
      const next = current === "dark" ? "light" : "dark";

      this.themePref = { mode: "manual", value: next };
      try { localStorage.setItem("sugarista_theme_pref", JSON.stringify(this.themePref)); } catch {}
      this.applyTheme();
    },
    resetThemeToAuto() {
      this.themePref = { mode: "auto", value: null };
      try {
        localStorage.setItem("sugarista_theme_pref", JSON.stringify(this.themePref));
      } catch {}
      this.applyTheme();
    },
    // Re-check the schedule every minute so the theme moves with the clock —
    // attribute swap only, never a reload.
    startThemeClock() {
      if (this.themeTimer) clearInterval(this.themeTimer);
      this.themeTimer = setInterval(() => {
        if (this.themePref?.mode !== "manual") {
          this.applyTheme();
        }
      }, 60_000);
    },
    destroy() {
      if (this.themeTimer) clearInterval(this.themeTimer);
      if (this.searchTypeTimer) clearTimeout(this.searchTypeTimer);
      if (this.scrollListenerBound && this._onWindowScroll) {
        window.removeEventListener("scroll", this._onWindowScroll);
        this.scrollListenerBound = false;
      }
    },
    bindPageScrollListener() {
      if (this.scrollListenerBound) {
        return;
      }
      this.scrollListenerBound = true;
      this._onWindowScroll = () => {
        this.stickyScrolled = window.scrollY > 90;
        this.showScrollTop = window.scrollY > 420;
      };
      window.addEventListener("scroll", this._onWindowScroll, { passive: true });
      this._onWindowScroll();
    },
    scrollToTop() {
      window.scrollTo({ top: 0, behavior: "smooth" });
    },
    /* ── search placeholder typewriter ──
       Types real item names from the menu inside the search box placeholder,
       then deletes them, word by word. Pauses (static placeholder) whenever
       the visitor has anything typed, and resumes when the field is emptied. */
    initSearchTypewriter() {
      if (this.searchTypeTimer) {
        clearTimeout(this.searchTypeTimer);
        this.searchTypeTimer = null;
      }

      const names = (this.items || [])
        .map((item) => (item.name || "").trim())
        .filter((name) => name)
        .filter((name, index, all) => all.indexOf(name) === index);

      if (!names.length) {
        this.placeholderText = this.settings.searchPlaceholder || "جستجو در منو";
        return;
      }

      // Start from a random word so repeat visitors see variety.
      let wordIndex = Math.floor(Math.random() * names.length);
      let chars = 0;
      let deleting = false;

      const TICK = 90;           // typing speed per character
      const DELETE_TICK = 45;    // deleting speed per character
      const HOLD_FULL = 1800;    // pause once a whole word is visible
      const HOLD_EMPTY = 400;    // pause after a word is fully erased

      const schedule = (delay) => {
        this.searchTypeTimer = setTimeout(() => {
          // Never let one bad tick kill the loop for good.
          try {
            step();
          } catch (error) {
            console.warn("search typewriter tick failed, retrying", error);
            schedule(500);
          }
        }, delay);
      };

      const step = () => {
        // Visitor is searching — show the calm static placeholder, keep idling.
        // searchUserTyping flips instantly on every keystroke (the x-model
        // debounced `search` updates ~200ms later and covers resets/filters).
        if (this.searchUserTyping || (this.search || "").trim() !== "") {
          this.placeholderText = this.settings.searchPlaceholder || "جستجو در منو";
          schedule(500);
          return;
        }

        const word = names[wordIndex];
        if (!deleting) {
          chars += 1;
          this.placeholderText = word.slice(0, chars);
          if (chars >= word.length) {
            deleting = true;
            schedule(HOLD_FULL);
          } else {
            schedule(TICK);
          }
        } else {
          chars -= 1;
          this.placeholderText = chars > 0 ? word.slice(0, chars) : word.slice(0, 1);
          if (chars <= 0) {
            // Erased fully — move to the next word after a small beat.
            deleting = false;
            chars = 0;
            this.placeholderText = "";
            wordIndex = (wordIndex + 1) % names.length;
            schedule(HOLD_EMPTY);
          } else {
            schedule(DELETE_TICK);
          }
        }
      };

      schedule(1200);
    },
    handleRouteState() {
      const params = new URLSearchParams(window.location.search);

      const paymentError = params.get("payment_error");
      if (paymentError) {
        this.checkoutError = paymentError;
        try {
          const cleanUrl = `${window.location.pathname}`;
          window.history.replaceState({}, "", cleanUrl);
        } catch {
          // ignore history errors
        }
        return;
      }

      const successCode = params.get("code");
      if (params.get("order") === "success" && successCode) {
        const discountCode = params.get("discount");
        const discountAmount = Number(params.get("discountAmount")) || 0;
        this.orderSuccess = discountCode && discountAmount > 0
          ? { trackingCode: successCode, discountCode, discountAmount }
          : { trackingCode: successCode };
        this.startOrderStatusPolling(successCode);
        return;
      }

      const splitOrderId = params.get("split");
      const splitPaymentId = params.get("payment");
      const authority = params.get("authority");
      if (splitOrderId && splitPaymentId && authority) {
        this.splitMockPayment = {
          orderId: splitOrderId,
          paymentId: splitPaymentId,
          authority
        };
        this.restorePendingPayment();
        return;
      }

      const payOrderId = params.get("pay");
      if (payOrderId && authority) {
        this.mockPayment = {
          orderId: payOrderId,
          authority
        };
        this.restorePendingPayment();
      }
    },
    restorePendingPayment() {
      try {
        const raw = window.sessionStorage.getItem("sugarista_pending_payment");
        if (!raw) {
          return;
        }

        this.pendingPayment = JSON.parse(raw);
        window.sessionStorage.removeItem("sugarista_pending_payment");
      } catch {
        this.pendingPayment = null;
      }
    },
    async loadSplitOrderFromRoute() {
      const params = new URLSearchParams(window.location.search);
      const splitOrderId = params.get("split");
      if (!splitOrderId || this.splitMockPayment) {
        return;
      }

      await this.refreshSplitOrder(splitOrderId);
    },
    async refreshSplitOrder(orderId) {
      this.splitLoading = true;
      try {
        const response = await fetch(`${this.apiBaseUrl}/orders/${orderId}/split-status`);
        if (!response.ok) {
          throw new Error("سفارش یافت نشد.");
        }

        this.splitOrder = await response.json();
        if (this.splitOrder.status === "Paid") {
          this.orderSuccess = { trackingCode: this.splitOrder.trackingCode };
        }
      } catch (error) {
        this.checkoutError = error.message || "بارگذاری وضعیت تسویه جداگانه با خطا مواجه شد.";
      } finally {
        this.splitLoading = false;
      }
    },
    get guestOptions() {
      const count = Number(this.checkoutForm.guestCount) || 2;
      return Array.from({ length: count }, (_, index) => index + 1);
    },
    get cartTotal() {
      return this.cart.reduce((total, line) => total + line.unitPrice * line.quantity, 0);
    },
    get automaticDiscountAmount() {
      return Number(this.cartProgress?.automaticDiscountTotal) || 0;
    },
    get tierProgress() {
      return this.cartProgress?.tier || null;
    },
    get discountedAddons() {
      return (this.addons || []).filter((addon) => Number(addon.specialOfferPrice) > 0);
    },
    get tierProgressPercent() {
      return Math.max(0, Math.min(100, Number(this.tierProgress?.progressPercent) || 0));
    },
    get tierProgressMessage() {
      const tier = this.tierProgress;
      if (!tier) {
        return "";
      }

      if (tier.nextThresholdAmount != null) {
        const reward =
          tier.nextValueKind === "Percentage"
            ? `${this.toPersianNumber(tier.nextValue)}٪ تخفیف`
            : `${this.formatPrice(tier.nextValue)} تخفیف`;
        return `${this.formatPrice(tier.remainingAmount)} دیگر بخرید تا ${reward} بگیرید`;
      }

      if (tier.appliedThresholdAmount != null) {
        const reward =
          tier.appliedValueKind === "Percentage"
            ? `${this.toPersianNumber(tier.appliedValue)}٪ تخفیف`
            : `${this.formatPrice(tier.appliedValue)} تخفیف`;
        return `تبریک! تخفیف پلکانی ${reward} فعال شد`;
      }

      return "";
    },
    get finalAmount() {
      const discount = Math.max(
        Number(this.appliedDiscount?.amount) || 0,
        this.automaticDiscountAmount
      );
      const final = this.cartTotal - discount;
      return Math.max(0, Math.round(final * 100) / 100);
    },
    get walletBalance() {
      const digits = this.toEnglishDigits(this.checkoutForm.customerPhone || "").replace(/\D/g, "");
      if (this.checkoutWallet?.phone === digits) {
        return Math.max(0, Number(this.checkoutWallet.wallet?.balance) || 0);
      }
      return 0;
    },
    get walletPayable() {
      return this.cart.length > 0 && !this.checkoutForm.isSplitBill && this.walletBalance > 0;
    },
    get walletPaymentMaxPercent() {
      const digits = this.toEnglishDigits(this.checkoutForm.customerPhone || "").replace(/\D/g, "");
      if (this.checkoutWallet?.phone === digits) {
        const percent = Number(this.checkoutWallet.wallet?.paymentMaxPercent);
        return percent > 0 && percent <= 100 ? percent : 100;
      }
      return 100;
    },
    get walletSpendAmount() {
      if (!this.checkoutForm.useWallet || !this.walletPayable) {
        return 0;
      }
      const capped = Math.floor(this.finalAmount * this.walletPaymentMaxPercent / 100);
      return Math.min(this.walletBalance, this.finalAmount, capped);
    },
    get checkoutPersonalCup() {
      const digits = this.toEnglishDigits(this.checkoutForm.customerPhone || "").replace(/\D/g, "");
      if (this.checkoutWallet?.phone === digits && this.checkoutWallet.personalCup?.enabled) {
        return this.checkoutWallet.personalCup;
      }
      return null;
    },
    get checkoutSubscription() {
      const digits = this.toEnglishDigits(this.checkoutForm.customerPhone || "").replace(/\D/g, "");
      if (this.checkoutWallet?.phone === digits && this.checkoutWallet.subscription) {
        return this.checkoutWallet.subscription;
      }
      return null;
    },
    get checkoutGroup() {
      const digits = this.toEnglishDigits(this.checkoutForm.customerPhone || "").replace(/\D/g, "");
      if (this.checkoutWallet?.phone === digits && this.checkoutWallet.group) {
        return this.checkoutWallet.group;
      }
      return null;
    },
    get payableAfterWallet() {
      const final = this.finalAmount - this.walletSpendAmount;
      return Math.max(0, Math.round(final * 100) / 100);
    },
    get paymentAmount() {
      return this.pendingPayment?.amount ?? this.finalAmount;
    },
    get paymentDiscount() {
      if (this.pendingPayment?.discountAmount > 0) {
        return { code: this.pendingPayment.code, amount: this.pendingPayment.discountAmount };
      }
      return this.appliedDiscount;
    },
    get splitPercentageTotal() {
      return this.checkoutForm.splitShares.reduce(
        (total, share) => total + Number(share.sharePercentage || 0),
        0
      );
    },
    get splitAmountTotal() {
      return this.checkoutForm.splitShares.reduce(
        (total, share) => total + Number(share.shareAmount || 0),
        0
      );
    },
    get splitAmountRemaining() {
      return this.cartTotal - this.splitAmountTotal;
    },
    get canSubmitCheckout() {
      if (this.salesClosed) {
        return false;
      }
      // مشتری لاگین‌شده با session، نام و شماره‌اش از حسابش تأمین می‌شود —
      // فقط برای مهمانِ بدون حساب، پر کردن نام و شماره الزامی است.
      if (!this.customerSession) {
        if (!this.checkoutForm.customerName.trim() || !this.checkoutForm.customerPhone.trim()) {
          return false;
        }
      } else if (!this.checkoutForm.customerPhone.trim()) {
        return false;
      }

      if (!this.checkoutForm.isSplitBill) {
        return true;
      }

      if (this.checkoutForm.splitBillMode === "ByPercentage") {
        return this.splitPercentageTotal === 100;
      }

      if (this.checkoutForm.splitBillMode === "ByCustomAmount") {
        return Math.abs(this.splitAmountRemaining) < 0.01 && this.splitAmountTotal > 0;
      }

      return true;
    },
    guestKey(guestNumber) {
      return `guest-${guestNumber}`;
    },
    guestLabel(guestNumber) {
      return `مهمان ${this.toPersianNumber(guestNumber)}`;
    },
    assignCartPayer(cartKey, guestNumber) {
      const line = this.cart.find((entry) => entry.cartKey === cartKey);
      if (!line) {
        return;
      }

      line.payerKey = this.guestKey(guestNumber);
      line.payerLabel = this.guestLabel(guestNumber);
      this.saveCart();
    },
    ensureCartPayerAssignments() {
      this.cart.forEach((line, index) => {
        if (!line.payerKey) {
          const guestNumber = (index % this.guestOptions.length) + 1;
          line.payerKey = this.guestKey(guestNumber);
          line.payerLabel = this.guestLabel(guestNumber);
        }
      });
      this.saveCart();
    },
    initSplitShares() {
      const count = Number(this.checkoutForm.guestCount) || 2;
      const mode = this.checkoutForm.splitBillMode;
      const basePercent = Math.floor(100 / count);
      const remainder = 100 - basePercent * count;
      const shares = [];

      for (let guestNumber = 1; guestNumber <= count; guestNumber += 1) {
        const payerKey = this.guestKey(guestNumber);
        const payerLabel = this.guestLabel(guestNumber);

        if (mode === "ByPercentage") {
          shares.push({
            payerKey,
            payerLabel,
            sharePercentage: guestNumber === count ? basePercent + remainder : basePercent,
            shareAmount: 0
          });
        } else if (mode === "ByCustomAmount") {
          shares.push({
            payerKey,
            payerLabel,
            sharePercentage: 0,
            shareAmount: 0
          });
        } else {
          shares.push({
            payerKey,
            payerLabel,
            sharePercentage: 0,
            shareAmount: 0
          });
        }
      }

      this.checkoutForm.splitShares = shares;
    },
    handleSplitBillToggle() {
      if (this.checkoutForm.isSplitBill) {
        this.initSplitShares();
        if (this.checkoutForm.splitBillMode === "ByItem") {
          this.ensureCartPayerAssignments();
        }
        return;
      }

      this.checkoutForm.splitShares = [];
    },
    handleSplitGuestCountChange() {
      this.initSplitShares();
      if (this.checkoutForm.splitBillMode === "ByItem") {
        this.ensureCartPayerAssignments();
      }
    },
    handleSplitBillModeChange() {
      this.initSplitShares();
      if (this.checkoutForm.splitBillMode === "ByItem") {
        this.ensureCartPayerAssignments();
      }
    },
    cartTotalForGuest(guestNumber) {
      const payerKey = this.guestKey(guestNumber);
      return this.cart
        .filter((line) => line.payerKey === payerKey)
        .reduce((total, line) => total + line.unitPrice * line.quantity, 0);
    },
    applyPageMetadata() {
      document.title = this.settings.browserTitle;

      const descriptionTag = document.querySelector('meta[name="description"]');
      if (descriptionTag) {
        descriptionTag.setAttribute("content", this.settings.metaDescription);
      }
    },
    loadCart() {
      try {
        const raw = window.localStorage.getItem(CART_STORAGE_KEY);
        this.cart = raw ? JSON.parse(raw) : [];
      } catch {
        this.cart = [];
      }
    },
    saveCart() {
      window.localStorage.setItem(CART_STORAGE_KEY, JSON.stringify(this.cart));
    },
    loadNotes() {
      try {
        const raw = window.localStorage.getItem(NOTES_STORAGE_KEY);
        const parsed = raw ? JSON.parse(raw) : [];
        this.notes = Array.isArray(parsed) ? parsed : [];
      } catch {
        this.notes = [];
      }
      try {
        this.notesMemo = window.localStorage.getItem(NOTES_MEMO_STORAGE_KEY) || "";
      } catch {
        this.notesMemo = "";
      }
    },
    saveNotes() {
      try {
        window.localStorage.setItem(NOTES_STORAGE_KEY, JSON.stringify(this.notes));
      } catch {
        // Storage disabled or private mode
      }
    },
    saveNotesMemo() {
      try {
        window.localStorage.setItem(NOTES_MEMO_STORAGE_KEY, this.notesMemo || "");
      } catch {
        // Storage disabled or private mode
      }
    },
    cartToken() {
      if (this.cartTokenValue) {
        return this.cartTokenValue;
      }

      try {
        let token = window.localStorage.getItem(CART_TOKEN_STORAGE_KEY);
        if (!token) {
          token = this.generateCartToken();
          window.localStorage.setItem(CART_TOKEN_STORAGE_KEY, token);
        }
        this.cartTokenValue = token;
      } catch {
        // Private mode or storage disabled: keep one token for this page view,
        // which is enough for a single reminder.
        this.cartTokenValue = this.generateCartToken();
      }

      return this.cartTokenValue;
    },
    generateCartToken() {
      if (window.crypto?.randomUUID) {
        return window.crypto.randomUUID();
      }
      return `cart-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
    },
    // ── کارت مهر / پروفایل مشتری ─────────────────────────────────────────
    restoreProfilePhone() {
      try {
        const phone = this.toEnglishDigits(window.localStorage.getItem(PROFILE_STORAGE_KEY) || "");
        if (phone) {
          this.profilePhone = phone;
          this.profilePhoneInput = this.toPersianDigits(phone);
          if (!this.checkoutForm.customerPhone.trim()) {
            this.checkoutForm.customerPhone = this.toPersianDigits(phone);
          }
        }
      } catch {
        // Private mode: اعضا فقط در همین بازدید فعال هستند.
      }
    },
    openProfile() {
      this.profileError = "";
      this.profileOpen = true;
      if (this.profilePhone) {
        this.loadProfile();
      }
    },
    profileGreetingName() {
      const raw = (this.profile?.persianName || this.customerSession?.persianName || "").trim();
      if (!raw) return "مشتری عزیز";
      const genericNames = new Set([
        "مهمان",
        "مهمان گرامی",
        "مشتری",
        "مشتری عزیز",
        "کاربر",
        "کاربر گرامی",
        "کاربر عزیز",
        "POS"
      ]);
      if (genericNames.has(raw)) return "مشتری عزیز";
      const ascii = this.toEnglishDigits(raw).replace(/[\s+\-()]/g, "");
      if (!ascii || /^\d+$/.test(ascii)) return "مشتری عزیز";
      return raw.endsWith("عزیز") ? raw : `${raw} عزیز`;
    },
    // ── ورود موبایلی با کد تایید پیامکی (OTP) ──────────────────────────────
    // مشتری شماره موبایلش را وارد می‌کند، کد ۶ رقمی پیامک می‌شود و پس از تایید
    // یک کوکی HttpOnly ماندگار (بر اساس تنظیمات سایت، پیش‌فرض ۶۰ روز) دریافت می‌کند.
    // «فقط منو را ببینم» بدون حساب جلو می‌رود و دیگر پاپ‌آپ باز نمی‌شود.
    AUTH_PROMPT_STORAGE_KEY: "sugarista_auth_prompt_skipped",
    async initCustomerAuth() {
      this.authPopupError = "";
      this.authOtpNotice = "";
      try {
        const response = await fetch(`${this.apiBaseUrl}/customers/auth/me`, { cache: "no-store" });
        if (response.ok) {
          const identity = await response.json();
          if (identity?.phoneNumber) {
            this.customerSession = identity;
            this.profilePhone = identity.phoneNumber;
            this.profilePhoneInput = this.toPersianDigits(identity.phoneNumber);
            try {
              window.localStorage.setItem(PROFILE_STORAGE_KEY, identity.phoneNumber);
            } catch {
              // Private mode
            }
            if (!this.checkoutForm.customerPhone.trim()) {
              this.checkoutForm.customerPhone = identity.phoneNumber;
            }
            if (!this.profile) {
              this.loadProfile();
            }
            return;
          }
        }
      } catch {
        // شبکه قطع است؛ این بار به‌عنوان مهمان ادامه بده
      }
      this.customerSession = null;
      this.profilePhone = null;
      let dismissed = false;
      try {
        dismissed = window.localStorage.getItem(this.AUTH_PROMPT_STORAGE_KEY) === "1";
      } catch {
        dismissed = false;
      }
      this.authPopupOpen = !dismissed;
    },
    startAuthOtpCooldown(seconds) {
      if (this.authOtpTimer) {
        window.clearInterval(this.authOtpTimer);
        this.authOtpTimer = null;
      }
      this.authOtpCooldown = Math.max(0, Number(seconds) || 0);
      if (this.authOtpCooldown <= 0) {
        return;
      }
      this.authOtpTimer = window.setInterval(() => {
        if (this.authOtpCooldown <= 1) {
          this.authOtpCooldown = 0;
          window.clearInterval(this.authOtpTimer);
          this.authOtpTimer = null;
        } else {
          this.authOtpCooldown -= 1;
        }
      }, 1000);
    },
    formatAuthCountdown(seconds) {
      const s = Math.max(0, Number(seconds) || 0);
      const mins = Math.floor(s / 60);
      const rem = s % 60;
      const padded = `${String(mins).padStart(2, "0")}:${String(rem).padStart(2, "0")}`;
      return this.toPersianDigits(padded);
    },
    resetAuthOtpStep() {
      this.authStep = "phone";
      this.authOtpCode = "";
      this.authOtpNotice = "";
      this.authPopupError = "";
      this.profileError = "";
    },
    async submitAuthPhone() {
      const digits = this.toEnglishDigits(this.authPhoneInput || "").replace(/\D/g, "");
      if (digits.length < 10) {
        this.authPopupError = "شماره موبایل معتبر وارد کنید (مثلاً ۰۹۱۲۳۴۵۶۷۸۹).";
        return;
      }
      await this.requestCustomerOtp(digits, true);
    },
    async requestCustomerOtp(phoneDigits, isAuthPopup = false) {
      this.authSubmitting = true;
      this.authPopupError = "";
      this.profileError = "";
      this.authOtpNotice = "";
      try {
        const response = await fetch(`${this.apiBaseUrl}/customers/auth/otp/request`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: this.jsonBody({ phoneNumber: phoneDigits })
        });
        const payload = await response.json().catch(() => ({}));
        if (!response.ok) {
          if (response.status === 429 && payload.retryAfterSeconds > 0) {
            this.authOtpPhone = payload.phoneNumber || phoneDigits;
            this.authStep = "otp";
            this.startAuthOtpCooldown(payload.retryAfterSeconds);
          }
          const fieldErrors = payload.errors ? Object.values(payload.errors).flat().join("، ") : "";
          throw new Error(payload.message || fieldErrors || payload.detail || payload.title || "ارسال کد تایید انجام نشد.");
        }
        this.authOtpPhone = payload.phoneNumber || phoneDigits;
        this.authOtpCode = payload.devOtpCode || "";
        this.authStep = "otp";
        this.authOtpNotice = payload.message || "کد تایید ۶ رقمی به شماره موبایل شما ارسال شد.";
        this.startAuthOtpCooldown(payload.retryAfterSeconds ?? 60);
        this.$nextTick(() => {
          const input = document.querySelector(".auth-otp-input");
          if (input) input.focus();
        });
        return true;
      } catch (error) {
        const msg = error.message || "ارسال کد تایید انجام نشد.";
        if (isAuthPopup) {
          this.authPopupError = msg;
        } else {
          this.profileError = msg;
        }
        return false;
      } finally {
        this.authSubmitting = false;
      }
    },
    handleAuthOtpInput(isAuthPopup = true) {
      const typed = (this.authOtpCode || "")
        .replace(/[٠-٩]/g, (d) => "۰۱۲۳۴۵۶۷۸۹"["٠١٢٣٤٥٦٧٨٩".indexOf(d)])
        .replace(/[^0-9۰-۹]/g, "")
        .slice(0, 6);
      this.authOtpCode = typed;
      const clean = this.toEnglishDigits(typed);
      if (clean.length === 6 && !this.authSubmitting) {
        this.verifyCustomerOtp(isAuthPopup);
      }
    },
    async verifyCustomerOtp(isAuthPopup = true) {
      const code = this.toEnglishDigits(this.authOtpCode || "").replace(/\D/g, "");
      if (code.length < 4) {
        const msg = "کد تایید ۶ رقمی پیامک‌شده را وارد کنید.";
        if (isAuthPopup) this.authPopupError = msg;
        else this.profileError = msg;
        return false;
      }
      this.authSubmitting = true;
      this.authPopupError = "";
      this.profileError = "";
      try {
        const response = await fetch(`${this.apiBaseUrl}/customers/auth/otp/verify`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: this.jsonBody({
            phoneNumber: this.authOtpPhone || this.authPhoneInput || this.profilePhoneInput,
            code
          })
        });
        const payload = await response.json().catch(() => ({}));
        if (!response.ok) {
          const fieldErrors = payload.errors ? Object.values(payload.errors).flat().join("، ") : "";
          throw new Error(fieldErrors || payload.detail || payload.title || "کد تایید نامعتبر است.");
        }
        this.customerSession = payload.customer;
        this.profilePhone = payload.customer.phoneNumber;
        this.profilePhoneInput = this.toPersianDigits(payload.customer.phoneNumber);
        try {
          window.localStorage.setItem(PROFILE_STORAGE_KEY, payload.customer.phoneNumber);
        } catch {
          // Private mode
        }
        if (!this.checkoutForm.customerPhone.trim()) {
          this.checkoutForm.customerPhone = payload.customer.phoneNumber;
        }
        this.authPopupOpen = false;
        this.resetAuthOtpStep();
        this.startAuthOtpCooldown(0);
        this.actionMessage = "ورود شما با موفقیت انجام شد. خوش آمدید!";
        await this.loadProfile();
        return true;
      } catch (error) {
        const msg = error.message || "کد تایید نامعتبر است.";
        if (isAuthPopup) this.authPopupError = msg;
        else this.profileError = msg;
        return false;
      } finally {
        this.authSubmitting = false;
      }
    },
    async resendCustomerOtp(isAuthPopup = true) {
      if (this.authOtpCooldown > 0 || this.authSubmitting) {
        return;
      }
      const targetPhone = this.authOtpPhone || this.toEnglishDigits(this.authPhoneInput || this.profilePhoneInput || "").replace(/\D/g, "");
      if (!targetPhone) {
        this.resetAuthOtpStep();
        return;
      }
      await this.requestCustomerOtp(targetPhone, isAuthPopup);
    },
    skipAuthPrompt() {
      this.authPopupOpen = false;
      this.resetAuthOtpStep();
      try {
        window.localStorage.setItem(this.AUTH_PROMPT_STORAGE_KEY, "1");
      } catch {
        // Private mode: همین بازدید skip است؛ بازدید بعدی دوباره پرسیده می‌شود
      }
    },
    async logoutCustomer() {
      try {
        await fetch(`${this.apiBaseUrl}/customers/auth/logout`, { method: "POST" });
      } catch {
        // خروج محلی را انجام بده؛ کوکی سرور هم در endpoint پاک می‌شود
      }
      this.customerSession = null;
      this.profileOpen = false;
      this.profile = null;
      this.profilePhone = null;
      this.profilePhoneInput = "";
      this.resetAuthOtpStep();
      this.startAuthOtpCooldown(0);
      this.checkoutForm.customerName = "";
      this.checkoutForm.customerPhone = "";
      this.checkoutForm.email = "";
      try {
        window.localStorage.removeItem(PROFILE_STORAGE_KEY);
        window.localStorage.removeItem(this.AUTH_PROMPT_STORAGE_KEY);
      } catch {
        // Private mode
      }
      this.actionMessage = "از حساب خارج شدی. دفعهٔ بعد دوباره با کد پیامکی وارد می‌شوی.";
    },
    closeProfile() {
      this.profileOpen = false;
      if (!this.profilePhone) {
        this.resetAuthOtpStep();
      }
    },
    profileStatusChip() {
      if (this.profile?.activeReward) {
        return "جایزهٔ آماده دارد";
      }
      if (this.profile?.loyaltyPoints > 0) {
        return `${this.toPersianNumber(this.profile.loyaltyPoints)} امتیاز`;
      }
      return "";
    },
    profileStampSlots() {
      const total = this.profile?.ordersPerCard || 0;
      const filled = Math.min(this.profile?.currentCardStamps ?? 0, total);
      return Array.from({ length: total }, (_, index) => index < filled);
    },
    async submitProfilePhone() {
      const digits = this.toEnglishDigits(this.profilePhoneInput || "").replace(/\D/g, "");
      if (digits.length < 10) {
        this.profileError = "شماره موبایل معتبر وارد کنید (مثلاً ۰۹۱۲۳۴۵۶۷۸۹).";
        return;
      }
      await this.requestCustomerOtp(digits, false);
    },
    initShamsiDatePickers() {
      if (window.__sugaristaJdpStarted || !window.jalaliDatepicker) {
        return;
      }
      window.jalaliDatepicker.startWatch({
        date: true,
        time: false,
        targetValueInput: "attr",
        targetValueType: "attr",
        minDate: "attr",
        maxDate: "attr",
        persianDigits: true,
        zIndex: 4500,
        autoReadOnlyInput: true,
        showTodayBtn: true,
        showEmptyBtn: true,
        showCloseBtn: true,
        hideAfterChange: true,
        separatorChars: {
          date: "/",
          between: " ",
          time: ":",
          targetDate: "-",
          targetBetween: "T",
          targetTime: ":"
        }
      });
      window.__sugaristaJdpStarted = true;
    },
    parseIsoDateLocal(isoDate) {
      if (!isoDate) return null;
      const match = String(isoDate).trim().match(/^(\d{4})-(\d{2})-(\d{2})/);
      if (!match) return null;
      const date = new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]), 12, 0, 0);
      return Number.isNaN(date.getTime()) ? null : date;
    },
    gregorianIsoToShamsiAscii(isoDate) {
      const date = this.parseIsoDateLocal(isoDate);
      if (!date) return "";
      try {
        const parts = new Intl.DateTimeFormat("en-US-u-ca-persian", {
          year: "numeric",
          month: "2-digit",
          day: "2-digit"
        }).formatToParts(date);
        const map = {};
        for (const p of parts) map[p.type] = p.value;
        if (!map.year || !map.month || !map.day) return "";
        return `${String(map.year).padStart(4, "0")}/${String(map.month).padStart(2, "0")}/${String(map.day).padStart(2, "0")}`;
      } catch {
        return "";
      }
    },
    formatShamsiDate(isoDate) {
      const ascii = this.gregorianIsoToShamsiAscii(isoDate);
      if (!ascii) return isoDate || "";
      const persian = "۰۱۲۳۴۵۶۷۸۹";
      return ascii.replace(/\d/g, (d) => persian[Number(d)]);
    },
    syncBirthdayFromPicker(event) {
      const visibleVal = event?.target?.value ?? this.birthdayShamsiDraft ?? "";
      this.birthdayShamsiDraft = visibleVal;
      queueMicrotask(() => {
        const hiddenEl = document.getElementById("profile-birthday-gregorian");
        const gregorianVal = hiddenEl?.value?.trim() || "";
        if (!visibleVal.trim()) {
          this.birthdayDraft = "";
        } else if (/^\d{4}-\d{2}-\d{2}/.test(gregorianVal)) {
          this.birthdayDraft = gregorianVal.slice(0, 10);
        }
      });
    },
    // ثبت/تغییر تاریخ تولد (خود-سرویس، فقط شمارهٔ موبایل). ادمین می‌تواند
    // این حق را از تنظیمات قفل کند؛ آنگاه پیام خطای «قفل توسط مدیریت» می‌آید.
    async saveBirthday() {
      const hiddenGregorian = document.getElementById("profile-birthday-gregorian")?.value?.trim() || "";
      if (!this.birthdayDraft && /^\d{4}-\d{2}-\d{2}/.test(hiddenGregorian)) {
        this.birthdayDraft = hiddenGregorian.slice(0, 10);
      }
      if (!this.profilePhone || !this.birthdayDraft) {
        return;
      }
      this.birthdaySaving = true;
      this.profileError = "";
      try {
        const response = await fetch(`${this.apiBaseUrl}/customers/profile/birthday`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: this.jsonBody({
            phoneNumber: this.profilePhone,
            dateOfBirth: this.birthdayDraft
          })
        });
        if (!response.ok) {
          const payload = await response.json().catch(() => ({}));
          throw new Error(payload.detail || payload.title || "ثبت تاریخ تولد انجام نشد.");
        }
        if (this.profile?.birthday) {
          this.profile = {
            ...this.profile,
            birthday: { ...this.profile.birthday, dateOfBirth: this.birthdayDraft }
          };
        }
      } catch (error) {
        this.profileError = error.message || "ثبت تاریخ تولد انجام نشد.";
      } finally {
        this.birthdaySaving = false;
      }
    },
    async openOrderHistory() {
      this.orderHistoryOpen = true;
      this.orderHistoryStatusFilter = "all";
      this.orderHistoryPage = 1;
      this.orderHistoryItems = [];
      this.expandedOrderIds = {};
      await this.fetchOrderHistory(1, false);
    },
    closeOrderHistory() {
      this.orderHistoryOpen = false;
    },
    async setOrderHistoryFilter(status) {
      if (this.orderHistoryStatusFilter === status) return;
      this.orderHistoryStatusFilter = status;
      this.orderHistoryPage = 1;
      this.orderHistoryItems = [];
      this.expandedOrderIds = {};
      await this.fetchOrderHistory(1, false);
    },
    async loadMoreOrderHistory() {
      if (this.orderHistoryLoading || !this.orderHistoryHasMore) return;
      await this.fetchOrderHistory(this.orderHistoryPage + 1, true);
    },
    toggleOrderHistoryCard(orderId) {
      this.expandedOrderIds = {
        ...this.expandedOrderIds,
        [orderId]: !this.expandedOrderIds[orderId]
      };
    },
    async fetchOrderHistory(page = 1, append = false) {
      this.orderHistoryLoading = true;
      this.orderHistoryError = "";
      try {
        const params = new URLSearchParams({
          page: String(page),
          pageSize: "12",
          status: this.orderHistoryStatusFilter || "all"
        });
        const response = await fetch(`${this.apiBaseUrl}/customers/my-orders?${params.toString()}`, {
          credentials: "include"
        });
        const payload = await response.json().catch(() => ({}));
        if (!response.ok) {
          throw new Error(payload.message || payload.detail || "خطا در دریافت تاریخچه سفارش‌ها.");
        }
        const incoming = Array.isArray(payload.orders) ? payload.orders : [];
        this.orderHistoryItems = append ? [...this.orderHistoryItems, ...incoming] : incoming;
        this.orderHistoryPage = payload.page || page;
        this.orderHistoryHasMore = Boolean(payload.hasMore);
        this.orderHistoryTotalCount = payload.totalCount ?? this.orderHistoryItems.length;
        this.orderHistoryTotalPaid = payload.totalPaidOrders ?? 0;
        this.orderHistoryTotalSpent = payload.totalSpent ?? 0;
        if (!append && incoming.length > 0) {
          this.expandedOrderIds = { [incoming[0].id]: true };
        }
      } catch (err) {
        this.orderHistoryError = err.message || "خطا در دریافت تاریخچه سفارش‌ها.";
      } finally {
        this.orderHistoryLoading = false;
      }
    },
    async loadProfile() {
      if (!this.profilePhone) {
        return;
      }
      this.profileLoading = true;
      this.profileError = "";
      try {
        const response = await fetch(`${this.apiBaseUrl}/customers/profile`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: this.jsonBody({ phoneNumber: this.profilePhone })
        });
        if (!response.ok) {
          throw new Error("خطا در دریافت پروفایل.");
        }
        this.profile = await response.json();
      } catch (error) {
        this.profile = null;
        this.profileError = error.message || "خطا در دریافت پروفایل.";
      } finally {
        this.profileLoading = false;
      // وقتی پروفایل تازه می‌آید، تاریخ تولد ثبت‌شده را در ادیتور پیش‌فرض بگذار.
      this.birthdayDraft = this.profile?.birthday?.dateOfBirth || "";
      this.birthdayShamsiDraft = this.gregorianIsoToShamsiAscii(this.birthdayDraft);
      }
    },
    forgetProfile() {
      this.profileOpen = false;
      this.profile = null;
      this.profilePhone = null;
      this.profilePhoneInput = "";
      try {
        window.localStorage.removeItem(PROFILE_STORAGE_KEY);
      } catch {
        // Private mode
      }
    },
    scheduleCartTracking() {
      window.clearTimeout(this.cartTrackTimer);
      this.cartTrackTimer = window.setTimeout(() => {
        this.trackCart();
      }, CART_TRACK_DEBOUNCE_MS);
    },
    async trackCart() {
      if (this.salesClosed) {
        return;
      }

      window.clearTimeout(this.cartTrackTimer);

      try {
        await fetch(`${this.apiBaseUrl}/carts/track`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          keepalive: true,
          body: this.jsonBody({
            cartToken: this.cartToken(),
            customerName: this.checkoutForm.customerName.trim() || null,
            phoneNumber: this.checkoutForm.customerPhone.trim() || null,
            email: (this.checkoutForm.email || "").trim() || null,
            items: this.cart.map((line) => ({
              menuItemId: line.menuItemId,
              sizeKey: line.sizeKey,
              quantity: line.quantity,
              modifierIds: line.modifierIds || []
            }))
          })
        });
      } catch {
        // Tracking is best-effort; a failed heartbeat must never block the
        // customer's shopping or checkout flow.
      }
    },
    scheduleCartProgress() {
      window.clearTimeout(this.cartProgressTimer);
      this.cartProgressTimer = window.setTimeout(() => {
        this.refreshCartProgress();
      }, CART_TRACK_DEBOUNCE_MS);
    },
    async refreshCartProgress() {
      if (this.salesClosed) {
        this.cartProgress = null;
        return;
      }

      if (!this.cart.length) {
        this.cartProgress = null;
        return;
      }

      window.clearTimeout(this.cartProgressTimer);

      try {
        const response = await fetch(`${this.apiBaseUrl}/discounts/cart-progress`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          keepalive: true,
          body: this.jsonBody({
            lines: this.cart.map((line) => ({
              menuItemId: line.menuItemId,
              categoryId: null,
              persianName: line.persianName,
              sizeKey: line.sizeKey,
              quantity: line.quantity,
              unitPrice: line.unitPrice
            }))
          })
        });

        if (!response.ok) {
          this.cartProgress = null;
          return;
        }

        this.cartProgress = await response.json();
      } catch {
        this.cartProgress = null;
      }
    },
    /* ── pickup scheduling (TASK-012) ─────────────────────────────── */
    async loadPickupSchedule() {
      this.pickupLoading = true;
      try {
        const response = await fetch(`${this.apiBaseUrl}/orders/pickup-slots`);
        if (!response.ok) {
          this.pickupSchedule = null;
          return;
        }

        const schedule = await response.json();
        this.pickupSchedule = schedule;
        if (!schedule?.enabled) {
          this.pickupSelectionActive = false;
          this.selectedDeliverySlot = null;
          this.selectedPickupDate = null;
          return;
        }

        // Keep the current selection valid; otherwise default to the first
        // open day that still has at least one free slot.
        const currentDay = (schedule.days || []).find((day) => day.date === this.selectedPickupDate);
        const fallbackDay =
          (schedule.days || []).find((day) => day.isOpen && (day.slots || []).some((slot) => !slot.isFull)) ||
          (schedule.days || []).find((day) => day.isOpen) ||
          null;

        if (!currentDay) {
          this.selectedPickupDate = fallbackDay?.date || null;
        }

        if (this.selectedDeliverySlot) {
          const stillAvailable = (schedule.days || []).some((day) =>
            (day.slots || []).some(
              (slot) => slot.deliveryAt === this.selectedDeliverySlot && !slot.isFull
            )
          );
          if (!stillAvailable) {
            this.selectedDeliverySlot = null;
          }
        }
      } catch {
        this.pickupSchedule = null;
      } finally {
        this.pickupLoading = false;
      }
    },
    get selectedPickupDay() {
      if (!this.pickupSchedule?.days || !this.selectedPickupDate) {
        return null;
      }
      return this.pickupSchedule.days.find((day) => day.date === this.selectedPickupDate) || null;
    },
    get selectedPickupSlotLabel() {
      if (!this.selectedDeliverySlot) {
        return "";
      }
      for (const day of this.pickupSchedule?.days || []) {
        const slot = (day.slots || []).find((entry) => entry.deliveryAt === this.selectedDeliverySlot);
        if (slot) {
          return `${day.weekdayLabel} ${day.dateLabel} — ساعت ${slot.timeLabel}`;
        }
      }
      return this.formatPickupDateTime(this.selectedDeliverySlot);
    },
    choosePickupMode() {
      this.pickupSelectionActive = true;
      if (!this.selectedPickupDate) {
        const fallback = (this.pickupSchedule?.days || []).find(
          (day) => day.isOpen && (day.slots || []).some((slot) => !slot.isFull)
        );
        this.selectedPickupDate = fallback?.date || null;
      }
    },
    chooseAsSoonAsPossible() {
      this.pickupSelectionActive = false;
      this.selectedDeliverySlot = null;
    },
    selectPickupDay(day) {
      if (!day || !day.isOpen) {
        return;
      }
      this.selectedPickupDate = day.date;
      this.pickupSelectionActive = true;
      const currentStillThere = (day.slots || []).some(
        (slot) => slot.deliveryAt === this.selectedDeliverySlot && !slot.isFull
      );
      if (!currentStillThere) {
        this.selectedDeliverySlot = null;
      }
    },
    selectPickupSlot(slot) {
      if (!slot || slot.isFull) {
        return;
      }
      this.selectedDeliverySlot = slot.deliveryAt;
      this.pickupSelectionActive = true;
      this.pickupError = "";
    },
    formatPickupDateTime(value) {
      if (!value) {
        return "";
      }
      try {
        return new Intl.DateTimeFormat("fa-IR", {
          timeZone: this.pickupSchedule?.timeZoneId || this.settings.timeZoneId || "Asia/Tehran",
          dateStyle: "full",
          timeStyle: "short"
        }).format(new Date(value));
      } catch {
        return new Date(value).toLocaleString("fa-IR");
      }
    },
    generateIdempotencyKey() {
      if (window.crypto?.randomUUID) {
        return window.crypto.randomUUID();
      }
      return `ck-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
    },
    startFlashSaleCountdown() {
      window.clearInterval(this.flashSaleTimer);
      const tick = () => {
        if (!this.flashSale?.endsAt) {
          window.clearInterval(this.flashSaleTimer);
          return;
        }
        const end = new Date(this.flashSale.endsAt).getTime();
        const now = Date.now();
        const diff = end - now;
        if (diff <= 0) {
          window.clearInterval(this.flashSaleTimer);
          this.flashSale = null;
          this.flashSaleRemaining = "";
          // Re-fetch menu so discounted prices revert automatically.
          this.refreshMenu();
          return;
        }
        const hours = Math.floor(diff / 3600000);
        const minutes = Math.floor((diff % 3600000) / 60000);
        const seconds = Math.floor((diff % 60000) / 1000);
        this.flashSaleRemaining = this.toPersianDigits(
          `${String(hours).padStart(2, "0")}:${String(minutes).padStart(2, "0")}:${String(seconds).padStart(2, "0")}`
        );
      };
      tick();
      this.flashSaleTimer = window.setInterval(tick, 1000);
    },
    async refreshMenu() {
      try {
        const response = await fetch(`${this.apiBaseUrl}/menu`);
        if (!response.ok) return;
        const menuData = await response.json();
        this.categories = (menuData.categories || []).map((category) => ({
          id: category.slug,
          label: category.label,
          imageUrl: this.absoluteImageUrl(category.imageUrl),
          order: category.displayOrder
        }));
        const categoryImageBySlug = Object.fromEntries(
          this.categories
            .filter((category) => Boolean(category.imageUrl))
            .map((category) => [category.id, category.imageUrl])
        );
        this.items = (menuData.items || []).map((item) => {
          const ownImageUrl = this.absoluteImageUrl(item.imageUrl);
          const categoryFallbackUrl = categoryImageBySlug[item.category] || "";
          return {
            ...item,
            imageUrl: ownImageUrl || categoryFallbackUrl,
            isCategoryFallbackImage: !ownImageUrl && Boolean(categoryFallbackUrl),
            tags: item.tags || [],
            allergens: item.allergens || [],
            variants: item.variants || [],
            galleryImageUrls: (item.galleryImageUrls || [])
              .map((url) => this.absoluteImageUrl(url))
              .filter(Boolean)
          };
        });
        this.addons = (menuData.addons || []).map((addon) => ({
          ...addon,
          tags: addon.tags || []
        }));
        this.modifiers = menuData.modifiers || [];
        this.flashSale = menuData.flashSale || null;
        if (this.flashSale) {
          this.startFlashSaleCountdown();
        }
        if (this.cart.length) {
          this.refreshCartProgress();
          this.loadPickupSchedule();
        }
      } catch {
        // ignore
      }
    },
    get cartCount() {
      return this.cart.reduce((total, line) => total + line.quantity, 0);
    },
    get notesCount() {
      return this.notes.reduce((total, line) => total + line.quantity, 0);
    },
    get notesTotal() {
      return this.notes.reduce((total, line) => total + line.unitPrice * line.quantity, 0);
    },
    get modalNoteGuestOptions() {
      return ["من", ...[2, 3, 4, 5, 6].map((num) => `نفر ${this.toPersianNumber(num)}`)];
    },
    get modalQuickNotePresets() {
      return ["کم‌شیرین", "یخ کم", "داغ", "بیرون‌بر", "شیر جو"];
    },
    get notePersonTabs() {
      const counts = new Map();
      for (const line of this.notes) {
        const tag = (line.noteTag || "").trim();
        if (tag) {
          counts.set(tag, (counts.get(tag) || 0) + line.quantity);
        }
      }
      return Array.from(counts.entries()).map(([tag, count]) => ({ tag, count }));
    },
    get filteredNotesList() {
      if (this.selectedNotePerson === "all") {
        return this.notes;
      }
      return this.notes.filter((line) => (line.noteTag || "").trim() === this.selectedNotePerson);
    },
    get selectedPersonSubtotal() {
      if (this.selectedNotePerson === "all") {
        return this.notesTotal;
      }
      return this.notes
        .filter((line) => (line.noteTag || "").trim() === this.selectedNotePerson)
        .reduce((sum, line) => sum + line.unitPrice * line.quantity, 0);
    },
    get counterCheckedCount() {
      return this.aggregatedCounterNotes.filter((group) => group.allChecked).length;
    },
    get activeTipStyle() {
      if (!this.activeTip) {
        return "";
      }
      return `top:${this.activeTip.top}px;left:${this.activeTip.left}px;width:${this.activeTip.width}px;--tip-arrow-x:${this.activeTip.arrowX}px;`;
    },
    get aggregatedCounterNotes() {
      const map = new Map();
      for (const line of this.notes) {
        const groupKey = `${line.cartKey}__${(line.noteText || "").trim()}`;
        if (!map.has(groupKey)) {
          map.set(groupKey, {
            groupKey,
            persianName: line.persianName,
            englishName: line.englishName,
            sizeLabel: line.sizeLabel,
            optionLabels: line.optionLabels || [],
            customDrinkSummary: line.customDrinkSummary || [],
            modifierLabels: line.modifierLabels || [],
            noteText: line.noteText || "",
            unitPrice: line.unitPrice,
            quantity: 0,
            guestTags: [],
            noteKeys: [],
            allChecked: true
          });
        }
        const entry = map.get(groupKey);
        entry.quantity += line.quantity;
        entry.noteKeys.push(line.noteKey);
        if (!line.checkedAtCounter) {
          entry.allChecked = false;
        }
        if (line.noteTag) {
          const tagLabel = line.quantity > 1
            ? `${line.noteTag} (${this.toPersianNumber(line.quantity)})`
            : line.noteTag;
          if (!entry.guestTags.includes(tagLabel)) {
            entry.guestTags.push(tagLabel);
          }
        }
      }
      return Array.from(map.values());
    },
    get salesClosed() {
      return (
        this.settings.isOnlineSalesEnabled === false ||
        this.settings.isOnlineOrderingAvailable === false
      );
    },
    get salesNoticeText() {
      if (this.settings.isOnlineOrderingAvailable === false) {
        // return "سفارش آنلاین هنوز فعال نشده است؛ لطفاً حضوری سفارش دهید.";
        return "";
      }

      const notice = (this.settings.onlineSalesNotice || "").trim();
      // return notice || "";
      return notice || "فروش آنلاین موقتاً غیرفعال است؛ می‌توانید حضوری سفارش دهید.";
    },
    // ── بنر ایونت و مناسبت (کنترل کامل از پنل ادمین) ────────────
    // eventBannerEnabled کل بنر را فعال/غیرفعال می‌کند؛ بدون تصویر هم بنر
    // رندر نمی‌شود و بازهٔ نمایش اختیاری آن را خودکار می‌بازد/می‌بندد.
    get eventBannerEnabled() {
      return this.settings.eventBannerEnabled === true;
    },
    get eventBannerImage() {
      return (this.settings.eventBannerImageUrl || "").trim();
    },
    get eventBannerTitle() {
      return (this.settings.eventBannerTitle || "").trim();
    },
    get eventBannerLink() {
      return (this.settings.eventBannerLinkUrl || "").trim();
    },
    get eventBannerVisible() {
      if (!this.eventBannerEnabled || !this.eventBannerImage) return false;
      const starts = this._parseEventDate(this.settings.eventBannerStartsAt);
      const ends = this._parseEventDate(this.settings.eventBannerEndsAt);
      const now = Date.now();
      if (starts && now < starts) return false;
      if (ends && now > ends) return false;
      return true;
    },
    _parseEventDate(value) {
      if (!value) return null;
      const time = new Date(value).getTime();
      return Number.isNaN(time) ? null : time;
    },
    get featuredItems() {
      return this.items.filter((item) => item.featured);
    },
    get bundleItemsList() {
      return this.items.filter((item) => this.isBundleItem(item) && item.isOrderable);
    },
    get hasFilters() {
      return Boolean(this.search) || this.selectedCategory !== "all";
    },
    get activeCategoryLabel() {
      if (this.selectedCategory === "all") {
        return "همه";
      }

      return this.categories.find((category) => category.id === this.selectedCategory)?.label || "همه";
    },
    get filteredItems() {
      const query = this.normalizeText(this.search);

      return this.items.filter((item) => {
        const matchesCategory =
          this.selectedCategory === "all" || item.category === this.selectedCategory;

        const haystack = this.normalizeText(
          [
            item.name,
            item.persianName,
            item.englishName,
            item.description,
            item.categoryLabel,
            item.volume,
            item.allergens.join(" "),
            ...(item.bundleItems || []).flatMap((b) => [b.persianName, b.englishName]),
            item.tags.join(" ")
          ].join(" ")
        );
        const matchesSearch = !query || haystack.includes(query);

        return matchesCategory && matchesSearch;
      });
    },
    get filteredGroups() {
      return this.categories
        .map((category) => ({
          id: category.id,
          label: category.label,
          items: this.filteredItems.filter((item) => item.category === category.id)
        }))
        .filter((group) => group.items.length > 0);
    },
    countForCategory(categoryId) {
      return this.items.filter((item) => item.category === categoryId).length;
    },
    // Uploaded picture paths are stored root-relative (/api/files/...);
    // legacy rows may also be relative. Resolve them against the current
    // origin so thumbnails never break.
    absoluteImageUrl(url) {
      if (!url) return null;
      return url.startsWith('/') ? window.location.origin + url : url;
    },
    setCategory(categoryId) {
      this.selectedCategory = categoryId;

      window.requestAnimationFrame(() => {
        const targetId = categoryId === "all" ? "menu" : `group-${categoryId}`;
        const target = document.getElementById(targetId);
        if (!target) {
          return;
        }

        const stickyNav = document.querySelector(".menu-sticky-shell");
        const stickyOffset = stickyNav ? stickyNav.offsetHeight + 12 : 72;
        const top = target.getBoundingClientRect().top + window.scrollY - stickyOffset;
        window.scrollTo({ top: Math.max(top, 0), behavior: "smooth" });
      });
    },
    resetFilters() {
      this.search = "";
      this.searchUserTyping = false;
      this.selectedCategory = "all";
    },
    clearSearch() {
      this.search = "";
      this.searchUserTyping = false;
    },
    selectCategoryTab(categoryId, event) {
      this.setCategory(categoryId);
      event?.currentTarget?.scrollIntoView?.({
        behavior: "smooth",
        inline: "center",
        block: "nearest"
      });
    },
    itemImages(item) {
      if (!item) {
        return [];
      }
      return Array.from(
        new Set([item.imageUrl, ...(item.galleryImageUrls || [])].filter(Boolean))
      );
    },
    cartQtyForItem(menuItemId) {
      return this.cart
        .filter((line) => line.menuItemId === menuItemId)
        .reduce((sum, line) => sum + line.quantity, 0);
    },
    openProductCard(item) {
      if (!item || !item.isOrderable) {
        return;
      }
      if (this.salesClosed) {
        this.openAddToNoteModal(item);
      } else {
        this.openAddToCartModal(item);
      }
    },
    openCartDrawer(view = "cart") {
      if (this.salesClosed) {
        return;
      }
      this.cartView = view;
      this.cartDrawerOpen = true;
      this.checkoutError = "";
      if (view === "checkout") {
        this.trackCart();
        this.refreshCartProgress();
        this.loadPickupSchedule();
        this.loadCheckoutWallet();
      }
      if (view === "checkout" && this.checkoutForm.isSplitBill) {
        if (this.checkoutForm.splitBillMode === "ByItem") {
          this.ensureCartPayerAssignments();
        } else if (!this.checkoutForm.splitShares.length) {
          this.initSplitShares();
        }
      }
    },
    closeCartDrawer() {
      this.cartDrawerOpen = false;
      this.cartView = "cart";
      this.checkoutError = "";
    },
    // ── کیف پول در تسویه حساب ─────────────────────────────────────
    // شناسایی مشتری فقط با شماره موبایل است: موجودی کیف پول همان‌جا که شماره
    // تایپ/تغییر می‌کند بی‌صدا از پروفایل گرفته می‌شود (بدون رمز و کد تایید).
    async loadCheckoutWallet() {
      const digits = this.toEnglishDigits(this.checkoutForm.customerPhone || "").replace(/\D/g, "");
      if (digits.length < 8) {
        this.checkoutWallet = null;
        this.checkoutForm.useWallet = false;
        return;
      }

      this.checkoutWalletLoading = true;
      try {
        const response = await fetch(`${this.apiBaseUrl}/customers/profile`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: this.jsonBody({ phoneNumber: digits })
        });
        const payload = response.ok ? await response.json() : null;
        // باکس به شماره‌ای که درخواست با آن ساخته شده قفل است تا اگر کاربر
        // شماره را عوض کرد، موجودی کسی دیگر نمایش داده نشود.
        this.checkoutWallet = payload
          ? {
              phone: digits,
              wallet: payload.wallet ?? null,
              group: payload.group ?? null,
              subscription: payload.subscription ?? null,
              personalCup: payload.personalCup ?? null
            }
          : null;
      } catch {
        this.checkoutWallet = null;
      } finally {
        this.checkoutWalletLoading = false;
        if (!this.walletPayable) {
          this.checkoutForm.useWallet = false;
        }
        if (!this.checkoutPersonalCup) {
          this.checkoutForm.personalCup = false;
        }
        if (!this.checkoutSubscription) {
          this.checkoutForm.useSubscription = false;
        }
      }
    },
    scrollToAddonSection() {
      this.$nextTick(() => {
        const target = document.querySelector(".addons-section");
        if (target) {
          target.scrollIntoView({ behavior: "smooth", block: "start" });
        }
      });
    },
    openAddToCartModal(item, mode = "cart", initialSizeKey = null) {
      if (!item.isOrderable || (this.salesClosed && mode !== "note")) {
        return;
      }

      const defaultVariant = this.defaultVariantForItem(item);
      const selectedSizeKey =
        initialSizeKey && item.variants?.some((v) => v.key === initialSizeKey)
          ? initialSizeKey
          : defaultVariant?.key || null;
      const builderProfile = this.builderProfileForItem(item.id);
      const builderAmounts = {};
      const builderSelected = [];

      if (builderProfile) {
        builderProfile.groups.forEach((group) => {
          group.options.forEach((option) => {
            if (group.inputType === "Slider") {
              builderAmounts[option.id] = Number(option.defaultAmount) || 0;
            } else if (option.isDefault) {
              builderSelected.push(option.id);
            }
          });
        });
      }

      // Per-item option groups (TASK-013): pre-select every available
      // default option so the popup opens with a sane, ready-to-confirm state.
      const optionGroups = item.optionGroups || [];
      const selectedOptionIds = [];
      optionGroups.forEach((group) => {
        (group.options || []).forEach((option) => {
          if (option.isDefault && option.isAvailable !== false) {
            selectedOptionIds.push(option.id);
          }
        });
      });

      this.addToCartModal = {
        item,
        mode: this.salesClosed ? "note" : mode,
        selectedSizeKey,
        selectedModifierIds: [],
        selectedOptionIds,
        quantity: 1,
        activeImageIndex: 0,
        builderAmounts,
        builderSelected,
        noteTag: "",
        noteText: "",
        builderError: "",
        optionError: ""
      };
    },
    selectModalImage(index) {
      if (!this.addToCartModal) {
        return;
      }
      this.addToCartModal.activeImageIndex = index;
    },
    modalActiveImage() {
      const images = this.itemImages(this.addToCartModal?.item);
      if (!images.length) {
        return null;
      }
      const idx = this.addToCartModal?.activeImageIndex || 0;
      return images[idx] || images[0];
    },
    openImageLightbox(item, startIndex = 0) {
      const images = this.itemImages(item);
      if (!images.length) {
        return;
      }
      const safeIndex = Math.max(0, Math.min(startIndex, images.length - 1));
      this.imageLightbox = {
        item,
        images,
        activeIndex: safeIndex
      };
    },
    closeImageLightbox() {
      this.imageLightbox = null;
    },
    stepLightboxImage(delta) {
      if (!this.imageLightbox?.images?.length) {
        return;
      }
      const len = this.imageLightbox.images.length;
      this.imageLightbox.activeIndex = (this.imageLightbox.activeIndex + delta + len) % len;
    },
    openAddToNoteModal(item) {
      this.openAddToCartModal(item, "note");
    },
    selectModalNoteGuest(guestLabel) {
      if (!this.addToCartModal) {
        return;
      }
      this.addToCartModal.noteTag =
        this.addToCartModal.noteTag === guestLabel ? "" : guestLabel;
    },
    hasModalQuickPreset(preset) {
      if (!this.addToCartModal) {
        return false;
      }
      const parts = (this.addToCartModal.noteText || "")
        .split("،")
        .map((s) => s.trim())
        .filter(Boolean);
      return parts.includes(preset);
    },
    toggleModalQuickPreset(preset) {
      if (!this.addToCartModal) {
        return;
      }
      const parts = (this.addToCartModal.noteText || "")
        .split("،")
        .map((s) => s.trim())
        .filter(Boolean);
      if (parts.includes(preset)) {
        this.addToCartModal.noteText = parts.filter((p) => p !== preset).join("، ");
      } else {
        parts.push(preset);
        this.addToCartModal.noteText = parts.join("، ");
      }
    },
    /* ── Smart Cross-Device Customer Tooltips ────────────────────────────── */
    syncMenuTooltips() {
      const overrides = this.settings?.menuTooltips || {};
      const next = {};
      for (const [key, def] of Object.entries(DEFAULT_MENU_TOOLTIPS)) {
        const override = overrides[key];
        if (override === "") {
          // Explicitly disabled by admin in Admin Panel
          continue;
        }
        const effectiveText = (typeof override === "string" && override.trim()) ? override.trim() : def.text;
        if (effectiveText) {
          next[key] = { label: def.label, text: effectiveText };
        }
      }
      this.resolvedTooltips = next;
      if (this.activeTip && !this.resolvedTooltips[this.activeTip.key]) {
        this.closeTip();
      }
    },
    hasTip(key) {
      return Boolean(this.resolvedTooltips?.[key]?.text);
    },
    isTipOpen(key) {
      return this.activeTip?.key === key;
    },
    repositionActiveTip() {
      if (!this.activeTip || !this.tipTriggerEl) {
        return;
      }
      if (!document.body.contains(this.tipTriggerEl)) {
        this.closeTip();
        return;
      }
      const rect = this.tipTriggerEl.getBoundingClientRect();
      if (rect.width === 0 && rect.height === 0) {
        this.closeTip();
        return;
      }
      const vw = window.innerWidth || document.documentElement.clientWidth || 360;
      const vh = window.innerHeight || document.documentElement.clientHeight || 640;
      const margin = 12;
      const bubbleWidth = Math.min(300, vw - margin * 2);
      const triggerCenterX = rect.left + rect.width / 2;
      const idealLeft = triggerCenterX - bubbleWidth / 2;
      const left = Math.max(margin, Math.min(vw - bubbleWidth - margin, Math.round(idealLeft)));
      const arrowX = Math.max(18, Math.min(bubbleWidth - 18, Math.round(triggerCenterX - left)));
      const spaceAbove = rect.top;
      const spaceBelow = vh - rect.bottom;
      const placement = spaceAbove < 145 && spaceBelow > spaceAbove ? "bottom" : "top";
      const top = placement === "bottom" ? Math.round(rect.bottom + 10) : Math.round(rect.top - 10);

      this.activeTip = {
        ...this.activeTip,
        top,
        left,
        width: bubbleWidth,
        arrowX,
        placement
      };
    },
    bindTipViewportListeners() {
      this.unbindTipViewportListeners();
      let rafId = null;
      const onViewportChange = () => {
        if (rafId) return;
        rafId = window.requestAnimationFrame(() => {
          rafId = null;
          this.repositionActiveTip();
        });
      };
      window.addEventListener("scroll", onViewportChange, { capture: true, passive: true });
      window.addEventListener("resize", onViewportChange, { passive: true });
      this.tipScrollCleanup = () => {
        if (rafId) window.cancelAnimationFrame(rafId);
        window.removeEventListener("scroll", onViewportChange, { capture: true });
        window.removeEventListener("resize", onViewportChange);
      };
    },
    unbindTipViewportListeners() {
      if (this.tipScrollCleanup) {
        this.tipScrollCleanup();
        this.tipScrollCleanup = null;
      }
    },
    openTipForTrigger(key, triggerEl, pinned = false) {
      const entry = this.resolvedTooltips?.[key];
      if (!entry || !triggerEl) {
        return;
      }
      window.clearTimeout(this.tipCloseTimer);
      window.clearTimeout(this.tipHoverTimer);
      this.tipTriggerEl = triggerEl;
      this.activeTip = {
        key,
        label: entry.label,
        text: entry.text,
        pinned,
        top: 0,
        left: 12,
        width: 280,
        arrowX: 140,
        placement: "top"
      };
      this.repositionActiveTip();
      this.bindTipViewportListeners();
    },
    toggleTip(key, event) {
      const triggerEl = event?.currentTarget;
      if (this.activeTip?.key === key && this.activeTip?.pinned) {
        this.closeTip();
        return;
      }
      this.openTipForTrigger(key, triggerEl, true);
    },
    hoverTip(key, event) {
      if (window.matchMedia && !window.matchMedia("(hover: hover) and (pointer: fine)").matches) {
        return;
      }
      const triggerEl = event?.currentTarget;
      if (this.activeTip?.key === key && this.activeTip?.pinned) {
        return;
      }
      window.clearTimeout(this.tipCloseTimer);
      window.clearTimeout(this.tipHoverTimer);
      this.tipHoverTimer = window.setTimeout(() => {
        this.openTipForTrigger(key, triggerEl, false);
      }, 60);
    },
    keepTipAlive() {
      window.clearTimeout(this.tipCloseTimer);
    },
    leaveTip() {
      window.clearTimeout(this.tipHoverTimer);
      if (this.activeTip?.pinned) {
        return;
      }
      window.clearTimeout(this.tipCloseTimer);
      this.tipCloseTimer = window.setTimeout(() => {
        if (!this.activeTip?.pinned) {
          this.closeTip();
        }
      }, 150);
    },
    closeTip() {
      window.clearTimeout(this.tipCloseTimer);
      window.clearTimeout(this.tipHoverTimer);
      this.activeTip = null;
      this.tipTriggerEl = null;
      this.unbindTipViewportListeners();
    },
    noteQtyForItem(menuItemId) {
      return this.notes
        .filter((line) => line.menuItemId === menuItemId)
        .reduce((sum, line) => sum + line.quantity, 0);
    },
    closeAddToCartModal() {
      this.addToCartModal = null;
    },
    trapFocus(event) {
      const container = event.currentTarget;
      const selector =
        'a[href],button:not([disabled]),input:not([disabled]),select:not([disabled]),textarea:not([disabled]),[tabindex]:not([tabindex="-1"])';
      const focusables = [...container.querySelectorAll(selector)].filter(
        (element) => element.offsetParent !== null || element === document.activeElement
      );

      if (!focusables.length) {
        return;
      }

      const first = focusables[0];
      const last = focusables[focusables.length - 1];

      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    },
    defaultVariantForItem(item) {
      if (!item.variants?.length) {
        return null;
      }

      return (
        item.variants.find((variant) => variant.key === "medium") ||
        item.variants[0]
      );
    },
    modalSelectedVariant() {
      if (!this.addToCartModal?.item?.variants?.length) {
        return null;
      }

      return (
        this.addToCartModal.item.variants.find(
          (variant) => variant.key === this.addToCartModal.selectedSizeKey
        ) || this.addToCartModal.item.variants[0]
      );
    },
    modalUnitPrice() {
      const componentsTotal = this.modalBuilderComponentsTotal();
      const optionsTotal = this.modalOptionsTotal();
      const variant = this.modalSelectedVariant();
      if (variant) {
        return (variant.specialOfferPrice || variant.price || 0) + componentsTotal + optionsTotal;
      }

      const item = this.addToCartModal?.item;
      if (!item) {
        return 0;
      }

      return (item.specialOfferPrice || item.price || 0) + componentsTotal + optionsTotal;
    },
    // ── Per-item option groups (TASK-013) ──────────────────────────────────
    // Required groups ("اجباری") always render first, optional ("دلخواه")
    // after them, each in its own section of the add-to-cart popup.
    modalOptionGroups() {
      const groups = this.addToCartModal?.item?.optionGroups || [];
      return [...groups].sort((left, right) => {
        if (left.isRequired !== right.isRequired) {
          return left.isRequired ? -1 : 1;
        }
        return (left.displayOrder ?? 0) - (right.displayOrder ?? 0);
      });
    },
    isOptionSelected(optionId) {
      return this.addToCartModal?.selectedOptionIds?.includes(optionId) ?? false;
    },
    optionGroupSelectionCount(group) {
      return (group.options || []).filter((option) => this.isOptionSelected(option.id)).length;
    },
    selectSingleOption(group, option) {
      if (!this.addToCartModal || option.isAvailable === false) {
        return;
      }

      // Radio semantics: one pick replaces every other option of this group.
      const groupOptionIds = (group.options || []).map((entry) => entry.id);
      this.addToCartModal.selectedOptionIds = [
        ...this.addToCartModal.selectedOptionIds.filter(
          (id) => !groupOptionIds.includes(id)
        ),
        option.id
      ];
      this.addToCartModal.optionError = "";
    },
    toggleMultiOption(group, option) {
      if (!this.addToCartModal || option.isAvailable === false) {
        return;
      }

      const groupOptionIds = (group.options || []).map((entry) => entry.id);
      if (this.isOptionSelected(option.id)) {
        this.addToCartModal.selectedOptionIds = this.addToCartModal.selectedOptionIds.filter(
          (id) => id !== option.id
        );
        this.addToCartModal.optionError = "";
        return;
      }

      if (this.optionGroupSelectionCount(group) >= (group.maxSelections || 1)) {
        this.addToCartModal.optionError =
          `حداکثر ${this.toPersianNumber(group.maxSelections || 1)} گزینه از «${group.persianName}» قابل انتخاب است.`;
        return;
      }

      this.addToCartModal.selectedOptionIds = [
        ...this.addToCartModal.selectedOptionIds,
        option.id
      ];
      this.addToCartModal.optionError = "";
    },
    modalOptionsTotal() {
      const groups = this.addToCartModal?.item?.optionGroups || [];
      const selected = this.addToCartModal?.selectedOptionIds || [];
      return groups
        .flatMap((group) => group.options || [])
        .filter((option) => selected.includes(option.id))
        .reduce((total, option) => total + (Number(option.priceDelta) || 0), 0);
    },
    modalOptionsLabels() {
      return this.modalOptionGroups()
        .flatMap((group) => group.options || [])
        .filter((option) => this.isOptionSelected(option.id))
        .map((option) => option.persianName);
    },
    optionsValidationError() {
      for (const group of this.modalOptionGroups()) {
        if (!group.isRequired) {
          continue;
        }
        const required = Number(group.minSelections) > 0 ? Number(group.minSelections) : 1;
        if (this.optionGroupSelectionCount(group) < required) {
          return required <= 1
            ? `انتخاب یک گزینه از «${group.persianName}» الزامی است.`
            : `حداقل ${this.toPersianNumber(required)} گزینه از «${group.persianName}» را انتخاب کنید.`;
        }
      }

      return "";
    },
    modalSizeLabel() {
      return this.modalSelectedVariant()?.label || null;
    },
    toggleModalModifier(modifierId) {
      if (!this.addToCartModal) {
        return;
      }

      const selected = this.addToCartModal.selectedModifierIds;
      if (selected.includes(modifierId)) {
        this.addToCartModal.selectedModifierIds = selected.filter((id) => id !== modifierId);
        return;
      }

      this.addToCartModal.selectedModifierIds = [...selected, modifierId];
    },
    isModalModifierSelected(modifierId) {
      return this.addToCartModal?.selectedModifierIds.includes(modifierId);
    },
    builderProfileForItem(menuItemId) {
      return (this.drinkBuilders || []).find(
        (profile) => profile.menuItemId === menuItemId
      ) || null;
    },
    modalBuilderProfile() {
      const itemId = this.addToCartModal?.item?.id;
      return itemId ? this.builderProfileForItem(itemId) : null;
    },
    unitLabel(unit) {
      const labels = {
        Gram: "گرم",
        Milliliter: "میلی‌لیتر",
        Piece: "عدد",
        Shot: "شات",
        Pump: "پمپ"
      };
      return labels[unit] || "";
    },
    builderAmount(optionId) {
      return Number(this.addToCartModal?.builderAmounts?.[optionId]) || 0;
    },
    setBuilderAmount(option, rawValue) {
      if (!this.addToCartModal) {
        return;
      }

      let next = Number(rawValue) || 0;
      const min = Number(option.minAmount) || 0;
      const max = Number(option.maxAmount) || 0;
      const step = Number(option.step) || 0;

      if (next > 0) {
        if (next < min) {
          next = min;
        }

        if (step > 0) {
          const steps = Math.round((next - min) / step);
          next = min + steps * step;
        }

        if (next > max) {
          next = max;
        }
      } else {
        next = 0;
      }

      this.addToCartModal.builderAmounts = {
        ...this.addToCartModal.builderAmounts,
        [option.id]: next
      };
      this.addToCartModal.builderError = "";
    },
    toggleBuilderAmount(option) {
      if (!this.addToCartModal) {
        return;
      }

      const current = this.builderAmount(option.id);
      const fallback = Number(option.defaultAmount) > 0
        ? Number(option.defaultAmount)
        : Number(option.minAmount) || Number(option.step) || 1;

      this.setBuilderAmount(option, current > 0 ? 0 : fallback);
    },
    isBuilderChoiceSelected(optionId) {
      return Boolean(this.addToCartModal?.builderSelected?.includes(optionId));
    },
    builderGroupSelectedCount(group) {
      const selected = this.addToCartModal?.builderSelected || [];
      return (group.options || []).filter((option) => selected.includes(option.id)).length;
    },
    canSelectBuilderChoice(group) {
      if (!this.addToCartModal) {
        return false;
      }

      if (group.selectionMode === "Single") {
        return true;
      }

      return this.builderGroupSelectedCount(group) < Math.max(1, Number(group.maxSelections) || 1);
    },
    toggleBuilderChoice(group, option) {
      if (!this.addToCartModal) {
        return;
      }

      const selected = this.addToCartModal.builderSelected || [];
      if (selected.includes(option.id)) {
        this.addToCartModal.builderSelected = selected.filter((id) => id !== option.id);
        this.addToCartModal.builderError = "";
        return;
      }

      if (group.selectionMode === "Single") {
        const groupOptionIds = (group.options || []).map((entry) => entry.id);
        this.addToCartModal.builderSelected = [
          ...selected.filter((id) => !groupOptionIds.includes(id)),
          option.id
        ];
        this.addToCartModal.builderError = "";
        return;
      }

      if (!this.canSelectBuilderChoice(group)) {
        this.addToCartModal.builderError =
          `حداکثر ${this.toPersianNumber(group.maxSelections)} گزینه از «${group.name}» قابل انتخاب است.`;
        return;
      }

      this.addToCartModal.builderSelected = [...selected, option.id];
      this.addToCartModal.builderError = "";
    },
    modalBuilderComponentsTotal() {
      const profile = this.modalBuilderProfile();
      if (!profile) {
        return 0;
      }

      let total = 0;
      profile.groups.forEach((group) => {
        group.options.forEach((option) => {
          if (group.inputType === "Slider") {
            total += this.builderAmount(option.id) * (Number(option.pricePerUnit) || 0);
            return;
          }

          if (this.isBuilderChoiceSelected(option.id)) {
            total += Number(option.pricePerUnit) || 0;
          }
        });
      });

      return Math.round(total * 100) / 100;
    },
    modalBuilderSummary() {
      const profile = this.modalBuilderProfile();
      if (!profile) {
        return [];
      }

      const labels = [];
      profile.groups.forEach((group) => {
        group.options.forEach((option) => {
          if (group.inputType === "Slider") {
            const amount = this.builderAmount(option.id);
            if (amount > 0) {
              labels.push(
                `${option.name} ${this.toPersianNumber(amount)} ${this.unitLabel(option.unit)}`
              );
            }
            return;
          }

          if (this.isBuilderChoiceSelected(option.id)) {
            labels.push(option.name);
          }
        });
      });

      return labels;
    },
    builderSelectionPayload() {
      const profile = this.modalBuilderProfile();
      if (!profile) {
        return null;
      }

      // Send every option explicitly, including zeros. This makes the submitted
      // composition authoritative so the server never re-adds a default the
      // customer deliberately removed.
      const selections = [];
      profile.groups.forEach((group) => {
        group.options.forEach((option) => {
          if (group.inputType === "Slider") {
            selections.push({ optionId: option.id, amount: this.builderAmount(option.id) });
            return;
          }

          selections.push({
            optionId: option.id,
            amount: this.isBuilderChoiceSelected(option.id) ? 1 : 0
          });
        });
      });

      return { profileId: profile.id, selections };
    },
    builderSignature() {
      const payload = this.builderSelectionPayload();
      if (!payload) {
        return "";
      }

      return payload.selections
        .map((selection) => `${selection.optionId}:${selection.amount}`)
        .sort()
        .join("_");
    },
    builderValidationError() {
      const profile = this.modalBuilderProfile();
      if (!profile) {
        return "";
      }

      for (const group of profile.groups) {
        const selectedCount = group.inputType === "Slider"
          ? group.options.filter((option) => this.builderAmount(option.id) > 0).length
          : this.builderGroupSelectedCount(group);
        const minimum = Math.max(group.isRequired ? 1 : 0, Number(group.minSelections) || 0);

        if (selectedCount < minimum) {
          return minimum <= 1
            ? `انتخاب حداقل یک گزینه از «${group.name}» الزامی است.`
            : `حداقل ${this.toPersianNumber(minimum)} گزینه از «${group.name}» را انتخاب کنید.`;
        }

        if (selectedCount > (Number(group.maxSelections) || 1)) {
          return `حداکثر ${this.toPersianNumber(group.maxSelections)} گزینه از «${group.name}» قابل انتخاب است.`;
        }

        if (group.inputType !== "Slider") {
          continue;
        }

        for (const option of group.options) {
          const amount = this.builderAmount(option.id);
          if (amount === 0) {
            continue;
          }

          if (amount < Number(option.minAmount) || amount > Number(option.maxAmount)) {
            return `مقدار «${option.name}» باید بین ${this.toPersianNumber(option.minAmount)} و ${this.toPersianNumber(option.maxAmount)} ${this.unitLabel(option.unit)} باشد.`;
          }
        }
      }

      return "";
    },
    buildCartKey(menuItemId, sizeKey, modifierIds, builderSignature = "", optionSignature = "") {
      const sortedModifiers = [...modifierIds].sort().join("-");
      const builderPart = builderSignature ? `-builder-${builderSignature}` : "";
      const optionPart = optionSignature ? `-opts-${optionSignature}` : "";
      return `${menuItemId}-${sizeKey || "default"}-${sortedModifiers}${builderPart}${optionPart}`;
    },
    buildNoteKey(cartKey, noteTag = "", noteText = "") {
      const tagPart = (noteTag || "").trim();
      const textPart = (noteText || "").trim();
      return `${cartKey}::tag:${tagPart}::note:${textPart}`;
    },
    buildValidatedModalLine() {
      if (!this.addToCartModal) {
        return null;
      }

      const validationError = this.builderValidationError();
      if (validationError) {
        this.addToCartModal.builderError = validationError;
        return null;
      }

      const optionValidationError = this.optionsValidationError();
      if (optionValidationError) {
        this.addToCartModal.optionError = optionValidationError;
        return null;
      }

      const { item, selectedSizeKey, selectedModifierIds, quantity } = this.addToCartModal;
      const selectedOptionIds = [...this.addToCartModal.selectedOptionIds];
      const optionLabels = this.modalOptionsLabels();
      const variant = item.variants?.length
        ? item.variants.find((entry) => entry.key === selectedSizeKey) || item.variants[0]
        : null;
      const basePrice = variant
        ? variant.specialOfferPrice || variant.price
        : item.specialOfferPrice || item.price;
      const componentsTotal = this.modalBuilderComponentsTotal();
      const optionsTotal = this.modalOptionsTotal();
      const unitPrice = Math.round((basePrice + componentsTotal + optionsTotal) * 100) / 100;
      const builderSummary = this.modalBuilderSummary();
      const customDrink = this.builderSelectionPayload();
      const builderSignature = this.builderSignature();
      const optionSignature = selectedOptionIds.length
        ? [...selectedOptionIds].sort().join("-")
        : "";
      const modifierLabels = this.modifiers
        .filter((modifier) => selectedModifierIds.includes(modifier.id))
        .map((modifier) => modifier.persianName);
      const cartKey = this.buildCartKey(
        item.id,
        variant?.key || null,
        selectedModifierIds,
        builderSignature,
        optionSignature
      );

      return {
        cartKey,
        menuItemId: item.id,
        persianName: item.persianName || item.name,
        englishName: item.englishName,
        sizeKey: variant?.key || null,
        sizeLabel: variant?.label || null,
        unitPrice,
        quantity,
        modifierIds: [...selectedModifierIds],
        modifierLabels,
        optionIds: selectedOptionIds,
        optionLabels,
        customDrink,
        customDrinkSummary: builderSummary,
        builderSignature,
        noteTag: (this.addToCartModal.noteTag || "").trim(),
        noteText: (this.addToCartModal.noteText || "").trim()
      };
    },
    confirmAddToCart() {
      if (!this.addToCartModal || this.salesClosed) {
        return;
      }

      const prepared = this.buildValidatedModalLine();
      if (!prepared) {
        return;
      }

      const existingLine = this.cart.find((line) => line.cartKey === prepared.cartKey);

      if (existingLine) {
        existingLine.quantity += prepared.quantity;
      } else {
        this.cart.push({
          cartKey: prepared.cartKey,
          menuItemId: prepared.menuItemId,
          persianName: prepared.persianName,
          englishName: prepared.englishName,
          sizeKey: prepared.sizeKey,
          sizeLabel: prepared.sizeLabel,
          unitPrice: prepared.unitPrice,
          quantity: prepared.quantity,
          modifierIds: prepared.modifierIds,
          modifierLabels: prepared.modifierLabels,
          optionIds: prepared.optionIds,
          optionLabels: prepared.optionLabels,
          customDrink: prepared.customDrink,
          customDrinkSummary: prepared.customDrinkSummary,
          builderSignature: prepared.builderSignature,
          payerKey: null,
          payerLabel: null
        });
      }

      this.saveCart();
      this.scheduleCartTracking();
      this.appliedDiscount = null;
      this.scheduleCartProgress();
      this.loadPickupSchedule();
      this.closeAddToCartModal();
      this.openCartDrawer("cart");
    },
    confirmAddToNotes() {
      const prepared = this.buildValidatedModalLine();
      if (!prepared) {
        return;
      }

      const noteKey = this.buildNoteKey(
        prepared.cartKey,
        prepared.noteTag,
        prepared.noteText
      );
      const existingLine = this.notes.find((line) => line.noteKey === noteKey);

      if (existingLine) {
        existingLine.quantity += prepared.quantity;
      } else {
        this.notes.push({
          noteKey,
          cartKey: prepared.cartKey,
          menuItemId: prepared.menuItemId,
          persianName: prepared.persianName,
          englishName: prepared.englishName,
          sizeKey: prepared.sizeKey,
          sizeLabel: prepared.sizeLabel,
          unitPrice: prepared.unitPrice,
          quantity: prepared.quantity,
          modifierIds: prepared.modifierIds,
          modifierLabels: prepared.modifierLabels,
          optionIds: prepared.optionIds,
          optionLabels: prepared.optionLabels,
          customDrink: prepared.customDrink,
          customDrinkSummary: prepared.customDrinkSummary,
          builderSignature: prepared.builderSignature,
          noteTag: prepared.noteTag,
          noteText: prepared.noteText,
          checkedAtCounter: false
        });
      }

      this.saveNotes();
      this.closeAddToCartModal();
      this.showNoteToast(`«${prepared.persianName}» به یادداشت سفارش اضافه شد`);
    },
    showNoteToast(message) {
      this.noteToast = message;
      window.clearTimeout(this.noteToastTimer);
      this.noteToastTimer = window.setTimeout(() => {
        this.noteToast = "";
      }, 3600);
    },
    dismissNoteToast() {
      window.clearTimeout(this.noteToastTimer);
      this.noteToast = "";
    },
    openNotesDrawer(viewMode = "list") {
      this.notesViewMode = viewMode;
      this.notesClearConfirm = false;
      this.editingNoteKey = null;
      this.dismissNoteToast();
      this.closeTip();
      this.notesDrawerOpen = true;
    },
    closeNotesDrawer() {
      this.notesDrawerOpen = false;
      this.notesClearConfirm = false;
      this.editingNoteKey = null;
      this.closeTip();
    },
    setNotesViewMode(viewMode) {
      this.notesViewMode = viewMode;
      this.editingNoteKey = null;
    },
    toggleEditNoteLine(noteKey) {
      this.editingNoteKey = this.editingNoteKey === noteKey ? null : noteKey;
    },
    resetCounterChecks() {
      this.notes.forEach((line) => {
        line.checkedAtCounter = false;
      });
      this.saveNotes();
    },
    updateNoteQuantity(noteKey, delta) {
      const line = this.notes.find((entry) => entry.noteKey === noteKey);
      if (!line) {
        return;
      }

      line.quantity += delta;
      if (line.quantity <= 0) {
        this.removeFromNotes(noteKey);
        return;
      }

      this.saveNotes();
    },
    updateNoteLineGuest(noteKey, guestLabel) {
      const line = this.notes.find((entry) => entry.noteKey === noteKey);
      if (!line) {
        return;
      }

      const wasEditing = this.editingNoteKey === noteKey;
      line.noteTag = line.noteTag === guestLabel ? "" : guestLabel;
      line.noteKey = this.buildNoteKey(line.cartKey, line.noteTag, line.noteText);
      if (wasEditing) {
        this.editingNoteKey = line.noteKey;
      }
      this.saveNotes();
    },
    updateNoteLineText(noteKey, text) {
      const line = this.notes.find((entry) => entry.noteKey === noteKey);
      if (!line) {
        return;
      }

      const wasEditing = this.editingNoteKey === noteKey;
      line.noteText = (text || "").trim();
      line.noteKey = this.buildNoteKey(line.cartKey, line.noteTag, line.noteText);
      if (wasEditing) {
        this.editingNoteKey = line.noteKey;
      }
      this.saveNotes();
    },
    toggleNoteLineChecked(noteKey) {
      const line = this.notes.find((entry) => entry.noteKey === noteKey);
      if (!line) {
        return;
      }

      line.checkedAtCounter = !line.checkedAtCounter;
      this.saveNotes();
    },
    toggleCounterGroupChecked(groupKey) {
      const group = this.aggregatedCounterNotes.find((entry) => entry.groupKey === groupKey);
      if (!group) {
        return;
      }

      const nextChecked = !group.allChecked;
      this.notes.forEach((line) => {
        if (group.noteKeys.includes(line.noteKey)) {
          line.checkedAtCounter = nextChecked;
        }
      });
      this.saveNotes();
    },
    removeFromNotes(noteKey) {
      this.notes = this.notes.filter((line) => line.noteKey !== noteKey);
      if (this.editingNoteKey === noteKey) {
        this.editingNoteKey = null;
      }
      if (
        this.selectedNotePerson !== "all" &&
        !this.notes.some((line) => (line.noteTag || "").trim() === this.selectedNotePerson)
      ) {
        this.selectedNotePerson = "all";
      }
      this.saveNotes();
    },
    promptClearNotes() {
      this.notesClearConfirm = true;
    },
    cancelClearNotes() {
      this.notesClearConfirm = false;
    },
    clearNotes() {
      this.notes = [];
      this.notesMemo = "";
      this.notesClearConfirm = false;
      this.selectedNotePerson = "all";
      this.editingNoteKey = null;
      this.saveNotes();
      this.saveNotesMemo();
    },
    moveNotesToCart() {
      if (this.salesClosed || !this.notes.length) {
        return;
      }

      const itemNotes = [];
      for (const noteLine of this.notes) {
        const existing = this.cart.find((entry) => entry.cartKey === noteLine.cartKey);
        if (existing) {
          existing.quantity += noteLine.quantity;
        } else {
          this.cart.push({
            cartKey: noteLine.cartKey,
            menuItemId: noteLine.menuItemId,
            persianName: noteLine.persianName,
            englishName: noteLine.englishName,
            sizeKey: noteLine.sizeKey,
            sizeLabel: noteLine.sizeLabel,
            unitPrice: noteLine.unitPrice,
            quantity: noteLine.quantity,
            modifierIds: [...(noteLine.modifierIds || [])],
            modifierLabels: [...(noteLine.modifierLabels || [])],
            optionIds: [...(noteLine.optionIds || [])],
            optionLabels: [...(noteLine.optionLabels || [])],
            customDrink: noteLine.customDrink || null,
            customDrinkSummary: [...(noteLine.customDrinkSummary || [])],
            builderSignature: noteLine.builderSignature || "",
            payerKey: null,
            payerLabel: null
          });
        }

        if (noteLine.noteText || noteLine.noteTag) {
          const prefix = noteLine.noteTag ? `${noteLine.noteTag} (${noteLine.persianName})` : noteLine.persianName;
          if (noteLine.noteText) {
            itemNotes.push(`${prefix}: ${noteLine.noteText}`);
          }
        }
      }

      const combinedNotes = [
        this.checkoutForm.note.trim(),
        ...itemNotes,
        (this.notesMemo || "").trim()
      ].filter(Boolean).join(" | ");

      if (combinedNotes) {
        this.checkoutForm.note = combinedNotes;
      }

      this.saveCart();
      this.scheduleCartTracking();
      this.appliedDiscount = null;
      this.scheduleCartProgress();
      this.loadPickupSchedule();
      this.closeNotesDrawer();
      this.openCartDrawer("cart");
    },
    formatNotesShareText() {
      if (!this.notes.length) {
        return "";
      }

      const lines = ["📝 یادداشت سفارش کافه:"];
      this.notes.forEach((line, idx) => {
        const details = [
          line.sizeLabel,
          ...(line.optionLabels || []),
          ...(line.customDrinkSummary || []),
          ...(line.modifierLabels || [])
        ].filter(Boolean);
        const detailStr = details.length ? ` (${details.join("، ")})` : "";
        const tagStr = line.noteTag ? ` [${line.noteTag}]` : "";
        const noteStr = line.noteText ? ` — توضیح: ${line.noteText}` : "";
        lines.push(
          `${this.toPersianNumber(idx + 1)}. ${this.toPersianNumber(line.quantity)}× ${line.persianName}${detailStr}${tagStr}${noteStr}`
        );
      });

      if ((this.notesMemo || "").trim()) {
        lines.push(`\n💬 یادداشت کلی: ${this.notesMemo.trim()}`);
      }
      lines.push(`\n💰 جمع تقریبی: ${this.formatPrice(this.notesTotal)}`);
      return lines.join("\n");
    },
    async copyNotesToClipboard() {
      const text = this.formatNotesShareText();
      if (!text) {
        return;
      }

      try {
        if (navigator.clipboard?.writeText) {
          await navigator.clipboard.writeText(text);
        } else {
          const area = document.createElement("textarea");
          area.value = text;
          area.style.position = "fixed";
          area.style.opacity = "0";
          document.body.appendChild(area);
          area.select();
          document.execCommand("copy");
          document.body.removeChild(area);
        }
        this.notesCopied = true;
        window.clearTimeout(this.notesCopyTimer);
        this.notesCopyTimer = window.setTimeout(() => {
          this.notesCopied = false;
        }, 2200);
      } catch {
        this.notesCopied = false;
      }
    },
    updateCartQuantity(cartKey, delta) {
      const line = this.cart.find((entry) => entry.cartKey === cartKey);
      if (!line) {
        return;
      }

      line.quantity += delta;
      if (line.quantity <= 0) {
        this.removeFromCart(cartKey);
        return;
      }

      this.saveCart();
      this.scheduleCartTracking();
      this.appliedDiscount = null;
      this.scheduleCartProgress();
      this.loadPickupSchedule();
    },
    removeFromCart(cartKey) {
      this.cart = this.cart.filter((line) => line.cartKey !== cartKey);
      this.saveCart();
      this.scheduleCartTracking();
      this.appliedDiscount = null;
      this.scheduleCartProgress();
      this.loadPickupSchedule();
    },
    clearCart() {
      this.cart = [];
      this.saveCart();
    },
    async submitCheckout(options = {}) {
      if (!this.cart.length) {
        return;
      }

      if (this.salesClosed) {
        this.checkoutError = this.salesNoticeText;
        return;
      }

      const acceptPriceChanges = options.acceptPriceChanges === true;

      this.checkoutLoading = true;
      this.checkoutError = "";
      this.appliedDiscount = null;
      this.checkoutConflict = null;
      this.actionError = "";

      if (!this.checkoutIdempotencyKey) {
        this.checkoutIdempotencyKey = this.generateIdempotencyKey();
      }

      try {
        if (this.checkoutForm.isSplitBill && this.checkoutForm.splitBillMode === "ByItem") {
          this.ensureCartPayerAssignments();
        }

        // Persist the contact details + cart snapshot before the order is
        // created, so an abandoned checkout can still be reminded about.
        await this.trackCart();

        const discountCode = this.toEnglishDigits(this.checkoutForm.discountCode || "").trim();
        let discountAmount = 0;

        if (discountCode) {
          const previewResponse = await fetch(`${this.apiBaseUrl}/discounts/preview`, {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: this.jsonBody({
              code: discountCode,
              deliveryFee: 0,
              channel: "online",
              isOnlinePayment: true,
              phoneNumber: this.checkoutForm.customerPhone.trim() || null,
              lines: this.cart.map((line) => ({
                menuItemId: line.menuItemId,
                categoryId: null,
                persianName: line.persianName,
                sizeKey: line.sizeKey,
                quantity: line.quantity,
                unitPrice: line.unitPrice,
                payerKey: line.payerKey || null
              }))
            })
          });

          const previewPayload = await previewResponse.json().catch(() => null);

          if (!previewResponse.ok) {
            throw new Error(previewPayload?.detail || previewPayload?.title || "این کد تخفیف معتبر نیست.");
          }

          const rejections = previewPayload?.rejections || [];
          if (rejections.length) {
            throw new Error(rejections[0]?.message || "این کد تخفیف معتبر نیست.");
          }

          discountAmount = Number(previewPayload?.discountTotal) || 0;

          if (discountAmount > 0) {
            this.appliedDiscount = { code: discountCode, amount: discountAmount };
          }
        }

        const splitShares =
          this.checkoutForm.isSplitBill &&
          this.checkoutForm.splitBillMode !== "ByItem"
            ? this.checkoutForm.splitShares.map((share) => ({
                payerKey: share.payerKey,
                payerLabel: share.payerLabel,
                sharePercentage:
                  this.checkoutForm.splitBillMode === "ByPercentage"
                    ? Number(this.toEnglishDigits(String(share.sharePercentage ?? ""))) || 0
                    : null,
                shareAmount:
                  this.checkoutForm.splitBillMode === "ByCustomAmount"
                    ? Number(this.toEnglishDigits(String(share.shareAmount ?? ""))) || 0
                    : null
              }))
            : null;

        // مشتریِ لاگین‌شده: نام از پروفایلش (یا شماره‌اش وقتی هنوز نامی ثبت
        // نکرده) همراه سفارش می‌رود تا فرم هر بار خالی نپرسد.
        const normalizedCustomerPhone = this.toEnglishDigits(this.checkoutForm.customerPhone || "").trim();
        const sessionCustomerName = this.checkoutForm.customerName.trim() ||
          (this.profile?.persianName || this.customerSession?.persianName || "").trim() ||
          normalizedCustomerPhone;

        const response = await fetch(`${this.apiBaseUrl}/orders/checkout`, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: this.jsonBody({
            customerName: sessionCustomerName,
            customerPhone: normalizedCustomerPhone,
            note: this.checkoutForm.note.trim() || null,
            discountCode: discountCode || null,
            redeemPoints: Number(this.toEnglishDigits(String(this.checkoutForm.redeemPoints ?? ""))) || 0,
            useWallet: this.checkoutForm.useWallet && this.walletPayable,
            personalCup: this.checkoutForm.personalCup && !!this.checkoutPersonalCup,
            useSubscription: this.checkoutForm.useSubscription && !!this.checkoutSubscription,
            deliveryAt: this.selectedDeliverySlot || null,
            isSplitBill: this.checkoutForm.isSplitBill,
            splitBillMode: this.checkoutForm.isSplitBill ? this.checkoutForm.splitBillMode : null,
            guestCount: this.checkoutForm.isSplitBill ? Number(this.checkoutForm.guestCount) : null,
            splitShares,
            idempotencyKey: this.checkoutIdempotencyKey,
            acceptPriceChanges,
            expectedTotalAmount: Math.round(this.cartTotal * 100) / 100,
            expectedLinePrices: this.cart.map((line) => ({
              clientLineKey: line.cartKey,
              menuItemId: line.menuItemId,
              sizeKey: line.sizeKey,
              unitPrice: line.unitPrice
            })),
            items: this.cart.map((line) => ({
              menuItemId: line.menuItemId,
              sizeKey: line.sizeKey,
              quantity: line.quantity,
              modifierIds: line.modifierIds || [],
              clientLineKey: line.cartKey,
              optionIds: line.optionIds || null,
              payerKey:
                this.checkoutForm.isSplitBill && this.checkoutForm.splitBillMode === "ByItem"
                  ? line.payerKey
                  : null,
              payerLabel:
                this.checkoutForm.isSplitBill && this.checkoutForm.splitBillMode === "ByItem"
                  ? line.payerLabel
                  : null,
              customDrink: line.customDrink || null
            }))
          })
        });

        if (!response.ok) {
          const payload = await response.json().catch(() => ({}));
          if (response.status === 409) {
            this.handleCheckoutConflict(payload);
            return;
          }
          throw new Error(payload.detail || payload.title || "ثبت سفارش با خطا مواجه شد.");
        }

        const result = await response.json();
        this.checkoutIdempotencyKey = null;
        this.checkoutConflict = null;
        this.acceptPriceChanges = false;

        // Wallet covered the whole order: no gateway step — redirect to the
        // success screen (?order=success&code=...) directly.
        if (result.requiresPayment === false) {
          this.clearCart();
          this.closeCartDrawer();
          window.location.href = this.resolveCheckoutRedirectUrl(result.redirectUrl);
          return;
        }

        // Carry the server-computed final amount and the applied discount into
        // the payment page. The redirect reloads the app, so in-memory state is
        // gone by then; sessionStorage keeps the two screens in sync.
        try {
          window.sessionStorage.setItem("sugarista_pending_payment", JSON.stringify({
            amount: Number(result.totalAmount) || this.finalAmount,
            code: this.appliedDiscount?.code || null,
            discountAmount: this.appliedDiscount?.amount || 0
          }));
        } catch {
          // Storage may be unavailable (private mode) — the payment page then
          // falls back to the in-memory values.
        }

        this.clearCart();
        this.closeCartDrawer();
        window.location.href = this.resolveCheckoutRedirectUrl(result.redirectUrl);
      } catch (error) {
        this.checkoutError = error.message || "ثبت سفارش با خطا مواجه شد.";
      } finally {
        this.checkoutLoading = false;
      }
    },
    resolveCheckoutRedirectUrl(rawUrl) {
      if (!rawUrl) return window.location.pathname || "/menu";
      try {
        const parsed = new URL(rawUrl, window.location.origin);
        const isInternalFlow =
          parsed.searchParams.has("pay") ||
          parsed.searchParams.has("split") ||
          parsed.searchParams.has("order");
        const isSameOrLocal =
          parsed.origin === window.location.origin ||
          parsed.hostname === "localhost" ||
          parsed.hostname === "127.0.0.1";
        if (isInternalFlow && isSameOrLocal) {
          const menuPath = window.location.pathname && window.location.pathname !== "/" ? window.location.pathname : "/menu";
          return `${window.location.origin}${menuPath}${parsed.search}`;
        }
        return parsed.toString();
      } catch {
        return rawUrl;
      }
    },
    handleCheckoutConflict(payload) {
      const code = payload?.code || "conflict";
      const message =
        payload?.detail || payload?.title || "ثبت سفارش نیازمند بررسی دوباره است.";

      if (code === "duplicate_order" && payload?.trackingCode) {
        // The same idempotency key already produced an order — send the
        // customer to its tracking screen instead of creating a second one.
        this.checkoutIdempotencyKey = null;
        this.clearCart();
        this.closeCartDrawer();
        const menuPath = window.location.pathname && window.location.pathname !== "/" ? window.location.pathname : "/menu";
        window.location.href = `${menuPath}?order=success&code=${encodeURIComponent(payload.trackingCode)}`;
        return;
      }

      this.checkoutConflict = {
        code,
        message,
        items: Array.isArray(payload?.items) ? payload.items : [],
        changes: Array.isArray(payload?.changes) ? payload.changes : [],
        nearestSlot: payload?.nearestSlot || null,
        oldItemsTotal: payload?.oldItemsTotal ?? null,
        newItemsTotal: payload?.newItemsTotal ?? null,
        newTotal: payload?.newTotal ?? null,
        trackingCode: payload?.trackingCode || null
      };
      this.checkoutError = message;

      if (
        ["slot_full", "slot_unavailable", "too_soon", "outside_hours", "closed_day", "invalid_slot", "beyond_max_days", "past_date", "scheduling_disabled"].includes(
          code
        )
      ) {
        this.loadPickupSchedule();
      }
    },
    dismissCheckoutConflict() {
      this.checkoutConflict = null;
      this.checkoutError = "";
    },
    async confirmPriceChanges() {
      if (!this.checkoutConflict?.changes?.length && this.checkoutConflict?.newItemsTotal == null) {
        return;
      }

      // Apply the new prices to the visible cart, then re-submit with the
      // explicit confirmation flag. The customer always sees the new total.
      for (const change of this.checkoutConflict.changes || []) {
        const line = this.cart.find((entry) => entry.cartKey === change.clientLineKey);
        if (line && Number(change.newUnitPrice) >= 0) {
          line.unitPrice = Number(change.newUnitPrice);
        }
      }

      this.checkoutConflict = null;
      this.checkoutError = "";
      await this.submitCheckout({ acceptPriceChanges: true });
    },
    removeUnavailableConflictItems() {
      const unavailableIds = new Set(
        (this.checkoutConflict?.items || []).map((item) => item.menuItemId)
      );
      if (!unavailableIds.size) {
        return;
      }

      this.cart = this.cart.filter((line) => !unavailableIds.has(line.menuItemId));
      this.saveCart();
      this.checkoutConflict = null;
      this.checkoutError = "";
      if (!this.cart.length) {
        this.cartView = "cart";
      }
      this.loadPickupSchedule();
    },
    async applyNearestPickupSlot() {
      const nearest = this.checkoutConflict?.nearestSlot;
      if (!nearest) {
        return;
      }

      await this.loadPickupSchedule();
      const day = (this.pickupSchedule?.days || []).find((entry) =>
        (entry.slots || []).some((slot) => slot.deliveryAt === nearest)
      );
      const slot = day?.slots?.find((entry) => entry.deliveryAt === nearest);
      if (!day || !slot) {
        this.checkoutError = "بازهٔ جایگزین دیگر موجود نیست؛ لطفاً زمان دیگری انتخاب کنید.";
        return;
      }

      this.selectedPickupDate = day.date;
      this.selectedDeliverySlot = slot.deliveryAt;
      this.pickupSelectionActive = true;
      this.checkoutConflict = null;
      this.checkoutError = "";
      await this.submitCheckout();
    },

    /* ── order status / cancel / reschedule (TASK-012) ────────────── */
    startOrderStatusPolling(trackingCode) {
      if (trackingCode) {
        try {
          const prev = JSON.parse(localStorage.getItem("sugarista_recent_orders") || "[]");
          const next = [trackingCode, ...(Array.isArray(prev) ? prev.filter((c) => c !== trackingCode) : [])].slice(0, 5);
          localStorage.setItem("sugarista_recent_orders", JSON.stringify(next));
        } catch {}
      }
      this.stopOrderStatusPolling();
      this.loadOrderStatus(trackingCode);
      this.orderStatusTimer = window.setInterval(
        () => this.loadOrderStatus(trackingCode),
        30000
      );
    },
    stopOrderStatusPolling() {
      if (this.orderStatusTimer) {
        window.clearInterval(this.orderStatusTimer);
        this.orderStatusTimer = null;
      }
    },
    async loadOrderStatus(trackingCode) {
      if (!trackingCode) {
        return;
      }
      this.orderStatusLoading = true;
      try {
        const response = await fetch(
          `${this.apiBaseUrl}/orders/status/${encodeURIComponent(trackingCode)}`
        );
        if (response.ok) {
          this.orderStatus = await response.json();
        }
      } catch {
        // Polling is best-effort; the success screen keeps the tracking code.
      } finally {
        this.orderStatusLoading = false;
      }
    },
    openCancelConfirm() {
      if (!this.orderStatus?.canCancel) {
        return;
      }
      this.actionError = "";
      this.actionMessage = "";
      this.cancelConfirmOpen = true;
    },
    closeCancelConfirm() {
      this.cancelConfirmOpen = false;
    },
    async confirmCancelScheduledOrder() {
      if (!this.orderStatus?.canCancel) {
        return;
      }

      this.cancelConfirmOpen = false;
      this.actionError = "";
      this.actionMessage = "";
      try {
        const response = await fetch(
          `${this.apiBaseUrl}/orders/${this.orderStatus.id}/cancel`,
          {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: this.jsonBody({ trackingCode: this.orderStatus.trackingCode })
          }
        );
        const payload = await response.json().catch(() => ({}));
        if (!response.ok) {
          throw new Error(payload.detail || payload.title || "لغو سفارش انجام نشد.");
        }

        this.actionMessage = payload.message || "سفارش لغو شد.";
        await this.loadOrderStatus(this.orderStatus.trackingCode);
        await this.loadPickupSchedule();
      } catch (error) {
        this.actionError = error.message || "لغو سفارش انجام نشد.";
      }
    },
    async openReschedule() {
      if (!this.orderStatus?.canReschedule) {
        return;
      }
      this.rescheduleOpen = true;
      this.cancelConfirmOpen = false;
      this.rescheduleError = "";
      this.actionError = "";
      this.rescheduleSlot = null;
      await this.loadPickupSchedule();
      if (!this.rescheduleDate) {
        const day = (this.pickupSchedule?.days || []).find(
          (entry) => entry.isOpen && (entry.slots || []).some((slot) => !slot.isFull)
        );
        this.rescheduleDate = day?.date || null;
      }
    },
    get rescheduleDay() {
      if (!this.pickupSchedule?.days || !this.rescheduleDate) {
        return null;
      }
      return this.pickupSchedule.days.find((day) => day.date === this.rescheduleDate) || null;
    },
    selectRescheduleDay(day) {
      if (!day || !day.isOpen) {
        return;
      }
      this.rescheduleDate = day.date;
      this.rescheduleSlot = null;
    },
    selectRescheduleSlot(slot) {
      if (!slot || slot.isFull) {
        return;
      }
      this.rescheduleSlot = slot.deliveryAt;
    },
    async submitReschedule() {
      if (!this.rescheduleSlot || !this.orderStatus?.id) {
        this.rescheduleError = "لطفاً یک بازهٔ جدید انتخاب کنید.";
        return;
      }

      this.rescheduleSaving = true;
      this.rescheduleError = "";
      this.actionError = "";
      try {
        const response = await fetch(
          `${this.apiBaseUrl}/orders/${this.orderStatus.id}/reschedule`,
          {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: this.jsonBody({
              trackingCode: this.orderStatus.trackingCode,
              deliveryAt: this.rescheduleSlot
            })
          }
        );
        const payload = await response.json().catch(() => ({}));
        if (!response.ok) {
          throw new Error(payload.detail || payload.title || "تغییر زمان انجام نشد.");
        }

        this.actionMessage = payload.message || "زمان تحویل تغییر کرد.";
        this.rescheduleOpen = false;
        this.rescheduleSlot = null;
        await this.loadOrderStatus(this.orderStatus.trackingCode);
        await this.loadPickupSchedule();
      } catch (error) {
        this.rescheduleError = error.message || "تغییر زمان انجام نشد.";
      } finally {
        this.rescheduleSaving = false;
      }
    },
    async confirmMockPayment() {
      if (this.splitMockPayment) {
        await this.confirmSplitMockPayment();
        return;
      }

      if (!this.mockPayment) {
        return;
      }

      this.paymentLoading = true;

      try {
        const response = await fetch(
          `${this.apiBaseUrl}/orders/${this.mockPayment.orderId}/confirm-mock`,
          {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: this.jsonBody({ authority: this.mockPayment.authority })
          }
        );

        if (!response.ok) {
          const payload = await response.json().catch(() => ({}));
          throw new Error(payload.title || payload.detail || "تأیید پرداخت با خطا مواجه شد.");
        }

        const result = await response.json();
        const successDiscount = this.pendingPayment?.discountAmount > 0
          ? { code: this.pendingPayment.code, amount: this.pendingPayment.discountAmount }
          : this.appliedDiscount;
        const successDiscountQuery = successDiscount?.amount > 0
          ? `&discount=${encodeURIComponent(successDiscount.code)}&discountAmount=${successDiscount.amount}`
          : "";
        const menuPath = window.location.pathname && window.location.pathname !== "/" ? window.location.pathname : "/menu";
        window.location.href = `${menuPath}?order=success&code=${encodeURIComponent(result.trackingCode)}${successDiscountQuery}`;
      } catch (error) {
        this.checkoutError = error.message || "تأیید پرداخت با خطا مواجه شد.";
      } finally {
        this.paymentLoading = false;
      }
    },
    cancelMockPayment() {
      const menuPath = window.location.pathname && window.location.pathname !== "/" ? window.location.pathname : "/menu";
      if (this.splitMockPayment) {
        window.location.href = `${menuPath}?split=${this.splitMockPayment.orderId}`;
        return;
      }

      window.location.href = menuPath;
    },
    async initiateSplitPayment(payerKey) {
      if (!this.splitOrder) {
        return;
      }

      this.checkoutError = "";
      this.checkoutLoading = true;

      try {
        const response = await fetch(
          `${this.apiBaseUrl}/orders/${this.splitOrder.id}/split-payment`,
          {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: this.jsonBody({ payerKey })
          }
        );

        if (!response.ok) {
          const payload = await response.json().catch(() => ({}));
          throw new Error(payload.detail || payload.title || "شروع پرداخت با خطا مواجه شد.");
        }

        const result = await response.json();
        window.location.href = this.resolveCheckoutRedirectUrl(result.redirectUrl);
      } catch (error) {
        this.checkoutError = error.message || "شروع پرداخت با خطا مواجه شد.";
      } finally {
        this.checkoutLoading = false;
      }
    },
    async confirmSplitMockPayment() {
      if (!this.splitMockPayment) {
        return;
      }

      this.paymentLoading = true;

      try {
        const response = await fetch(
          `${this.apiBaseUrl}/orders/${this.splitMockPayment.orderId}/split-payment/${this.splitMockPayment.paymentId}/confirm-mock`,
          {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: this.jsonBody({ authority: this.splitMockPayment.authority })
          }
        );

        if (!response.ok) {
          const payload = await response.json().catch(() => ({}));
          throw new Error(payload.detail || payload.title || "تأیید پرداخت با خطا مواجه شد.");
        }

        const result = await response.json();
        const menuPath = window.location.pathname && window.location.pathname !== "/" ? window.location.pathname : "/menu";
        if (result.isFullyPaid) {
          const successDiscount = this.pendingPayment?.discountAmount > 0
            ? { code: this.pendingPayment.code, amount: this.pendingPayment.discountAmount }
            : this.appliedDiscount;
          const successDiscountQuery = successDiscount?.amount > 0
            ? `&discount=${encodeURIComponent(successDiscount.code)}&discountAmount=${successDiscount.amount}`
            : "";
          window.location.href = `${menuPath}?order=success&code=${encodeURIComponent(result.trackingCode)}${successDiscountQuery}`;
          return;
        }

        window.location.href = `${menuPath}?split=${this.splitMockPayment.orderId}`;
      } catch (error) {
        this.checkoutError = error.message || "تأیید پرداخت با خطا مواجه شد.";
      } finally {
        this.paymentLoading = false;
      }
    },
    dismissOrderSuccess() {
      this.stopOrderStatusPolling();
      this.orderSuccess = null;
      this.orderStatus = null;
      this.actionMessage = "";
      this.actionError = "";
      this.cancelConfirmOpen = false;
      this.rescheduleOpen = false;
      this.rescheduleSlot = null;
      window.history.replaceState({}, "", "/");
    },
    normalizeText(value) {
      return this.toEnglishDigits(value == null ? "" : value.toString())
        .toLowerCase()
        .replaceAll("ي", "ی")
        .replaceAll("ك", "ک")
        .trim();
    },
    formatPrice(value) {
      return `${new Intl.NumberFormat("fa-IR", {
        minimumFractionDigits: 0,
        maximumFractionDigits: 2
      }).format(Number(value) || 0)} تومان`;
    },
    formatPriceCompact(value) {
      return new Intl.NumberFormat("fa-IR", {
        minimumFractionDigits: 0,
        maximumFractionDigits: 0
      }).format(Number(value) || 0);
    },
    walletMoveLabel(type) {
      const labels = {
        TopUp: "شارژ",
        Cashback: "کش‌بک",
        Purchase: "پرداخت سفارش",
        Refund: "برگشت وجه",
        Adjustment: "اصلاح"
      };
      return labels[type] || type;
    },
    formatShamsi(value) {
      if (!value) {
        return "";
      }
      try {
        return new Date(value).toLocaleDateString("fa-IR", {
          year: "numeric", month: "short", day: "numeric"
        });
      } catch {
        return "";
      }
    },
    displayPrice(item) {
      if (!item) return 0;
      const candidates = [item.specialOfferPrice, item.discountedPrice].filter((v) => v != null);
      return candidates.length ? Math.min(...candidates) : (item.price || 0);
    },
    hasOffer(item) {
      if (!item) return false;
      return (
        (item.specialOfferPrice && item.specialOfferPrice < item.price) ||
        (item.discountedPrice && item.discountedPrice < item.price)
      );
    },
    discountPercent(item) {
      if (this.isBundleItem(item)) {
        const pct = this.bundleSavingsPercent(item);
        if (pct > 0) return pct;
      }
      return item.discountPercent || null;
    },
    syncBlogRssLink() {
      const existing = document.querySelector('link[rel="alternate"][type="application/rss+xml"][href="/mag/feed.xml"]');
      if (this.settings.isBlogEnabled === true) {
        if (!existing) {
          const link = document.createElement("link");
          link.rel = "alternate";
          link.type = "application/rss+xml";
          link.title = `مجله قهوه ${this.settings.cafeName || "شوگریستا"}`;
          link.href = "/mag/feed.xml";
          document.head.appendChild(link);
        }
      } else if (existing) {
        existing.remove();
      }
    },
    isBundleItem(item) {
      return Boolean(item?.isBundle && Array.isArray(item?.bundleItems) && item.bundleItems.length > 0);
    },
    bundleRegularTotal(item) {
      if (!this.isBundleItem(item)) return 0;
      if (Number(item.bundleRegularTotal) > 0) {
        return Number(item.bundleRegularTotal);
      }
      return item.bundleItems.reduce((sum, c) => sum + (Number(c.linePrice) || 0), 0);
    },
    bundleSavingsAmount(item) {
      if (!this.isBundleItem(item)) return 0;
      const regular = this.bundleRegularTotal(item);
      const price = Number(this.displayPrice(item)) || 0;
      return regular > price ? regular - price : 0;
    },
    bundleSavingsPercent(item) {
      const regular = this.bundleRegularTotal(item);
      const savings = this.bundleSavingsAmount(item);
      if (regular <= 0 || savings <= 0) return 0;
      return Math.round((savings / regular) * 100);
    },
    bundleHeadlineComparison(item) {
      if (!this.isBundleItem(item)) return "";
      const regular = this.bundleRegularTotal(item);
      const price = this.displayPrice(item);
      const savings = this.bundleSavingsAmount(item);
      if (savings <= 0) return "";
      return `به‌جای ${this.formatPriceCompact(regular)} تومان، فقط با ${this.formatPriceCompact(price)} تومان (${this.formatPriceCompact(savings)} تومان سود شما)`;
    },
    variantDisplayPrice(variant) {
      const candidates = [variant.specialOfferPrice, variant.discountedPrice].filter((v) => v != null);
      return candidates.length ? Math.min(...candidates) : variant.price;
    },
    variantHasOffer(variant) {
      return (
        (variant.specialOfferPrice && variant.specialOfferPrice < variant.price) ||
        (variant.discountedPrice && variant.discountedPrice < variant.price)
      );
    },
    defaultVolumeUnit(item) {
      const text = [
        item?.categoryLabel,
        item?.category,
        item?.persianName,
        item?.name,
        item?.englishName
      ]
        .filter(Boolean)
        .join(" ");
      const isFood =
        /کیک|دسر|شیرینی|کوکی|کروسان|بیکری|تارت|براونی|مافین|دونات|وافل|پنکیک|چیزکیک|تیرامیسو|صبحانه|ساندویچ|سالاد|پاستا|برگر|پیتزا|اسنک|بشقاب|خوراکی|باگل|(?:^|[\s\-،/()])(?:پای|نان|تست|غذا)(?:$|[\s\-،/()])|\b(?:cake|dessert|pastry|cookie|croissant|bakery|sandwich|salad|breakfast|food|brownie|tart|pie|waffle|pancake|cheesecake|tiramisu)\b/i.test(
          text
        );
      return isFood ? "گرم" : "میلی‌لیتر";
    },
    formatVolumeLabel(rawVolume, item = null) {
      const trimmed = String(rawVolume ?? "").trim();
      if (!trimmed) {
        return "";
      }

      const normalized = this.toEnglishDigits(trimmed).replace(/٫/g, ".");
      const match = normalized.match(/^(\d+(?:[.,]\d+)?)\s*(.*)$/);
      if (!match) {
        return this.toPersianDigits(trimmed);
      }

      const numericPart = match[1].replace(",", ".");
      const parsedNum = Number(numericPart);
      const formattedNum = Number.isFinite(parsedNum)
        ? this.toPersianNumber(parsedNum)
        : this.toPersianDigits(numericPart);

      const rawUnit = (match[2] || "").trim();
      const unitKey = rawUnit.toLowerCase().replace(/\./g, "").replace(/\s+/g, " ");
      const unitMap = {
        "": this.defaultVolumeUnit(item),
        ml: "میلی‌لیتر",
        cc: "میلی‌لیتر",
        "میل": "میلی‌لیتر",
        "میلی لیتر": "میلی‌لیتر",
        "میلی‌لیتر": "میلی‌لیتر",
        "سی سی": "میلی‌لیتر",
        "سی‌سی": "میلی‌لیتر",
        g: "گرم",
        gr: "گرم",
        gm: "گرم",
        gram: "گرم",
        grams: "گرم",
        "گرم": "گرم",
        kg: "کیلوگرم",
        kilo: "کیلوگرم",
        kilogram: "کیلوگرم",
        "کیلو": "کیلوگرم",
        "کیلوگرم": "کیلوگرم",
        l: "لیتر",
        lt: "لیتر",
        ltr: "لیتر",
        liter: "لیتر",
        litre: "لیتر",
        "لیتر": "لیتر",
        oz: "اونس",
        "اونس": "اونس",
        pc: "عدد",
        pcs: "عدد",
        piece: "عدد",
        pieces: "عدد",
        "عدد": "عدد",
        shot: "شات",
        shots: "شات",
        "شات": "شات",
        scoop: "اسکوپ",
        scoops: "اسکوپ",
        "اسکوپ": "اسکوپ",
        slice: "برش",
        slices: "برش",
        "برش": "برش"
      };

      const resolvedUnit = unitMap[unitKey] ?? this.toPersianDigits(rawUnit);
      return `${formattedNum} ${resolvedUnit}`;
    },
    itemMeta(item) {
      return [
        item.preparingDurationMinutes ? `${this.toPersianNumber(item.preparingDurationMinutes)} دقیقه آماده‌سازی` : "",
        item.calories ? `${this.toPersianNumber(item.calories)} کالری` : "",
        this.formatVolumeLabel(item.volume, item),
        item.taxPercent ? `مالیات ${this.toPersianNumber(item.taxPercent)}٪` : ""
      ].filter(Boolean);
    },
    toEnglishDigits(value) {
      return window.SugaristaDigits ? window.SugaristaDigits.toEnglishDigits(value) : value;
    },
    toPersianDigits(value) {
      return window.SugaristaDigits ? window.SugaristaDigits.toPersianDigits(value) : String(value ?? "");
    },
    jsonBody(payload) {
      const normalized = window.SugaristaDigits
        ? window.SugaristaDigits.normalizePayloadDigits(payload)
        : payload;
      return JSON.stringify(normalized);
    },
    formatTypedDigits(value, script = null) {
      if (value === null || value === undefined || value === "") {
        return "";
      }
      if (script === "latin") {
        return this.toEnglishDigits(String(value));
      }
      return this.toPersianDigits(String(value));
    },
    setSplitSharePercentage(index, rawValue, inputEl = null) {
      const share = this.checkoutForm.splitShares[index];
      if (!share) {
        return;
      }
      const { english, script } = window.SugaristaDigits.sanitizeNumericInput(rawValue, {
        allowDecimal: true,
        allowNegative: false,
        preserveScript: true
      });
      if (script) {
        share._pctScript = script;
      }
      if (english === "") {
        share.sharePercentage = "";
        return;
      }
      const num = Number(english);
      if (Number.isFinite(num) && num > 100) {
        share.sharePercentage = 100;
        if (inputEl) {
          inputEl.value = this.formatTypedDigits(100, share._pctScript);
        }
        return;
      }
      share.sharePercentage = english.endsWith(".") || /\.\d*0$/.test(english) ? english : num;
    },
    finalizeSplitSharePercentage(index) {
      const share = this.checkoutForm.splitShares[index];
      if (!share) {
        return;
      }
      const num = Number(this.toEnglishDigits(String(share.sharePercentage ?? "")));
      share.sharePercentage = Number.isFinite(num) ? Math.max(0, Math.min(100, num)) : 0;
    },
    setSplitShareAmount(index, rawValue) {
      const share = this.checkoutForm.splitShares[index];
      if (!share) {
        return;
      }
      const { english, script } = window.SugaristaDigits.sanitizeNumericInput(rawValue, {
        allowDecimal: false,
        allowNegative: false,
        preserveScript: true
      });
      if (script) {
        share._amtScript = script;
      }
      share.shareAmount = english === "" ? "" : Math.max(0, Number(english));
    },
    finalizeSplitShareAmount(index) {
      const share = this.checkoutForm.splitShares[index];
      if (!share) {
        return;
      }
      const num = Number(this.toEnglishDigits(String(share.shareAmount ?? "")));
      share.shareAmount = Number.isFinite(num) ? Math.max(0, num) : 0;
    },
    setRedeemPoints(rawValue) {
      const { english, script } = window.SugaristaDigits.sanitizeNumericInput(rawValue, {
        allowDecimal: false,
        allowNegative: false,
        preserveScript: true
      });
      if (script) {
        this.checkoutForm._redeemPointsScript = script;
      }
      this.checkoutForm.redeemPoints = english;
    },
    toPersianNumber(value) {
      if (value === null || value === undefined || value === "") {
        return "۰";
      }
      const normalized = typeof value === "string" ? Number(this.toEnglishDigits(value)) : Number(value);
      if (!Number.isFinite(normalized)) {
        return this.toPersianDigits(value);
      }
      return new Intl.NumberFormat("fa-IR").format(normalized);
    },
    callHref() {
      const phone = this.toEnglishDigits(this.settings.contactPhone || "").trim();
      return `tel:${phone}`;
    },
    instagramHref() {
      return this.settings.instagramUrl || "#";
    }
  }));
});
