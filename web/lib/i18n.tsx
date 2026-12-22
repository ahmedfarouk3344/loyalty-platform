"use client";

import { createContext, useCallback, useContext, useEffect, useMemo, useSyncExternalStore } from "react";

export type Locale = "ar" | "en";

export const dictionaries = {
  ar: {
    dir: "rtl",
    brandTagline: "بطاقات ولاء رقمية لمطعمك ومتجرك",
    signIn: "تسجيل الدخول",
    signOut: "تسجيل الخروج",
    email: "البريد الإلكتروني",
    password: "كلمة المرور",
    language: "English",
    join: "انضم للبرنامج",
    loading: "جارٍ التحميل…",
    save: "حفظ",
    cancel: "إلغاء",
    add: "إضافة",
    edit: "تعديل",
    delete: "حذف",
    retry: "إعادة المحاولة",
    error: "حدث خطأ",
    empty: "لا يوجد شيء هنا بعد",
    dashboard: "لوحة التحكم",
    business: "النشاط",
    branches: "الفروع",
    employees: "الموظفون",
    programs: "برامج الولاء",
    customers: "العملاء",
    customer: "العميل",
    overview: "نظرة عامة",
    scanner: "الماسح",
    admin: "إدارة المنصة",
    name: "الاسم",
    phone: "رقم الهاتف",
    code: "الكود",
    status: "الحالة",
    actions: "إجراءات",
    balance: "الرصيد",
    points: "نقاط",
    stamps: "أختام",
    visits: "زيارات",
    card: "البطاقة",
    stampGoal: "هدف الأختام",
    rewards: "المكافآت",
    rules: "القواعد",
    cost: "التكلفة",
    active: "نشط",
    inactive: "متوقف",
    fullName: "الاسم بالكامل",
    phoneHint: "مثال: 01012345678",
    consent: "أوافق على حفظ بياناتي لاستخدامها في برنامج الولاء.",
    enrolled: "تم إنشاء بطاقتك",
    cardNumber: "رقم البطاقة",
    addToGoogleWallet: "أضف إلى محفظة Google",
    appleUnavailable: "بطاقة Apple Wallet غير متاحة حاليًا، استخدم البطاقة أدناه.",
    enrollFailed: "تعذّر إتمام التسجيل",
    scanTitle: "امسح بطاقة العميل",
    startCamera: "تشغيل الكاميرا",
    stopCamera: "إيقاف الكاميرا",
    cameraDenied: "لم يتم السماح باستخدام الكاميرا. يمكنك إدخال رقم البطاقة يدويًا.",
    cameraUnavailable: "الكاميرا غير متاحة على هذا الجهاز.",
    manualEntry: "إدخال رقم البطاقة يدويًا",
    validate: "تحقق",
    addStamp: "إضافة ختم",
    addPoints: "إضافة نقاط",
    redeem: "استبدال مكافأة",
    duplicateScan: "هذا الكود مستخدم بالفعل. اطلب من العميل تحديث البطاقة.",
    scanAgain: "مسح بطاقة أخرى",
    customerNotFound: "لم يتم العثور على البطاقة",
    success: "تم",
    rewardReady: "العميل استحق مكافأة",
    tenants: "المشاغلون",
    tenant: "النشاط",
    plan: "الخطة",
    createdAt: "تاريخ الإنشاء",
    businessProfile: "بيانات النشاط",
    branding: "الهوية",
    brandColor: "لون العلامة",
    accent: "اللون الثانوي",
    supportEmail: "بريد الدعم",
    maxStampsPerScan: "أقصى أختام للمسح",
    maxPointsPerScan: "أقصى نقاط للمسح",
    qrLifetime: "صلاحية كود QR (ثانية)",
    selfEnrollment: "السماح بالتسجيل الذاتي",
    totalCustomers: "إجمالي العملاء",
    activeCards: "بطاقات نشطة",
    stampsIssued: "أختام ممنوحة",
    pointsIssued: "نقاط ممنوحة",
    recentActivity: "أحدث الحركات",
    ledger: "سجل الحركات",
    view: "عرض",
    back: "رجوع",
    required: "هذا الحقل مطلوب",
    loginFailed: "بيانات الدخول غير صحيحة",
    notAuthorized: "ليس لديك صلاحية لهذا الإجراء",
    type: "النوع",
    jobTitle: "المسمى الوظيفي",
    branch: "الفرع",
    roles: "الأدوار",
    newProgram: "برنامج جديد",
    programType: "نوع البرنامج",
    stamp: "أختام",
    point: "نقاط",
    visit: "زيارات",
    rewardName: "اسم المكافأة",
    costStamps: "أختام مطلوبة",
    costPoints: "نقاط مطلوبة",
    scanHint: "وجّه الكاميرا نحو كود QR في بطاقة العميل",
    processing: "جارٍ التنفيذ…",
    sessionExpired: "انتهت الجلسة، سجّل الدخول مرة أخرى",
  },
  en: {
    dir: "ltr",
    brandTagline: "Digital loyalty cards for your restaurant or shop",
    signIn: "Sign in",
    signOut: "Sign out",
    email: "Email",
    password: "Password",
    language: "العربية",
    join: "Join the program",
    loading: "Loading…",
    save: "Save",
    cancel: "Cancel",
    add: "Add",
    edit: "Edit",
    delete: "Delete",
    retry: "Retry",
    error: "Something went wrong",
    empty: "Nothing here yet",
    dashboard: "Dashboard",
    business: "Business",
    branches: "Branches",
    employees: "Employees",
    programs: "Loyalty programs",
    customers: "Customers",
    customer: "Customer",
    overview: "Overview",
    scanner: "Scanner",
    admin: "Platform admin",
    name: "Name",
    phone: "Phone",
    code: "Code",
    status: "Status",
    actions: "Actions",
    balance: "Balance",
    points: "Points",
    stamps: "Stamps",
    visits: "Visits",
    card: "Card",
    stampGoal: "Stamp goal",
    rewards: "Rewards",
    rules: "Rules",
    cost: "Cost",
    active: "Active",
    inactive: "Inactive",
    fullName: "Full name",
    phoneHint: "e.g. 01012345678",
    consent: "I agree to my details being stored for this loyalty program.",
    enrolled: "Your card is ready",
    cardNumber: "Card number",
    addToGoogleWallet: "Add to Google Wallet",
    appleUnavailable: "Apple Wallet is not available yet — use the card below.",
    enrollFailed: "Enrollment could not be completed",
    scanTitle: "Scan a customer card",
    startCamera: "Start camera",
    stopCamera: "Stop camera",
    cameraDenied: "Camera permission was denied. You can type the card number instead.",
    cameraUnavailable: "No camera is available on this device.",
    manualEntry: "Enter the card number manually",
    validate: "Check card",
    addStamp: "Add stamp",
    addPoints: "Add points",
    redeem: "Redeem reward",
    duplicateScan: "This code has already been used. Ask the customer to refresh their card.",
    scanAgain: "Scan another card",
    customerNotFound: "Card not found",
    success: "Done",
    rewardReady: "This customer has earned a reward",
    tenants: "Tenants",
    tenant: "Business",
    plan: "Plan",
    createdAt: "Created",
    businessProfile: "Business profile",
    branding: "Branding",
    brandColor: "Brand colour",
    accent: "Accent colour",
    supportEmail: "Support email",
    maxStampsPerScan: "Max stamps per scan",
    maxPointsPerScan: "Max points per scan",
    qrLifetime: "QR lifetime (seconds)",
    selfEnrollment: "Allow self enrollment",
    totalCustomers: "Customers",
    activeCards: "Active cards",
    stampsIssued: "Stamps issued",
    pointsIssued: "Points issued",
    recentActivity: "Recent activity",
    ledger: "Ledger",
    view: "View",
    back: "Back",
    required: "This field is required",
    loginFailed: "Email or password is incorrect",
    notAuthorized: "You do not have permission for this action",
    type: "Type",
    jobTitle: "Job title",
    branch: "Branch",
    roles: "Roles",
    newProgram: "New program",
    programType: "Program type",
    stamp: "Stamp",
    point: "Points",
    visit: "Visits",
    rewardName: "Reward name",
    costStamps: "Stamps cost",
    costPoints: "Points cost",
    scanHint: "Point the camera at the QR code on the customer's card",
    processing: "Working…",
    sessionExpired: "Session expired, please sign in again",
  },
} as const;

export type Dict = { [K in keyof typeof dictionaries.ar]: string };

type LocaleContextValue = {
  locale: Locale;
  dir: "rtl" | "ltr";
  t: Dict;
  setLocale: (locale: Locale) => void;
  toggle: () => void;
};

const LocaleContext = createContext<LocaleContextValue | null>(null);
const STORAGE_KEY = "loyalty.locale";

// A tiny external store. The browser is the source of truth for the chosen language, so the
// provider subscribes to it instead of copying it into state inside an effect.
const listeners = new Set<() => void>();

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

function getSnapshot(): Locale {
  return window.localStorage.getItem(STORAGE_KEY) === "en" ? "en" : "ar";
}

// The server always renders Arabic, which is the default language.
function getServerSnapshot(): Locale {
  return "ar";
}

function writeLocale(next: Locale) {
  window.localStorage.setItem(STORAGE_KEY, next);
  listeners.forEach((listener) => listener());
}

export function LocaleProvider({ children }: { children: React.ReactNode }) {
  const locale = useSyncExternalStore(subscribe, getSnapshot, getServerSnapshot);

  useEffect(() => {
    document.documentElement.lang = locale;
    document.documentElement.dir = dictionaries[locale].dir;
  }, [locale]);

  const setLocale = useCallback((next: Locale) => writeLocale(next), []);

  const value = useMemo<LocaleContextValue>(
    () => ({
      locale,
      dir: dictionaries[locale].dir,
      t: dictionaries[locale] as unknown as Dict,
      setLocale,
      toggle: () => setLocale(locale === "ar" ? "en" : "ar"),
    }),
    [locale, setLocale],
  );

  return <LocaleContext.Provider value={value}>{children}</LocaleContext.Provider>;
}

export function useLocale(): LocaleContextValue {
  const context = useContext(LocaleContext);
  if (!context) throw new Error("useLocale must be used inside LocaleProvider");
  return context;
}
