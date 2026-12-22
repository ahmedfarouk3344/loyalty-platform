export type AuthUser = {
  id: string;
  email: string;
  fullName: string;
  isTenantOwner: boolean;
  roles: string[];
  permissions: string[];
  employeeId: string | null;
  branchId: string | null;
};

export type AuthTenant = {
  id: string;
  name: string;
  slug: string;
  defaultLanguage: string;
  timeZone: string;
};

export type AuthResponse = {
  accessToken: string;
  expiresInSeconds: number;
  refreshToken: string;
  user: AuthUser;
  tenant: AuthTenant;
};

export type TenantSettings = {
  brandName: string;
  brandColorHex: string;
  accentColorHex: string;
  logoUrl: string | null;
  walletLogoUrl: string | null;
  walletIconUrl: string | null;
  supportEmail: string | null;
  supportPhone: string | null;
  qrTokenLifetimeSeconds: number;
  allowSelfEnrollment: boolean;
  pointsExpiryDays: number | null;
  maxStampsPerScan: number;
  maxPointsPerScan: number;
};

export type Business = {
  id: string;
  name: string;
  slug: string;
  status: string;
  contactEmail: string;
  contactPhone: string | null;
  timeZone: string;
  defaultLanguage: string;
  settings: TenantSettings | null;
  createdAt: string;
};

export type Branch = {
  id: string;
  name: string;
  code: string;
  address: string | null;
  city: string | null;
  country: string | null;
  phone: string | null;
  timeZone: string;
  isActive: boolean;
};

export type Employee = {
  id: string;
  userId: string;
  fullName: string;
  email: string;
  employeeCode: string;
  jobTitle: string;
  branchId: string | null;
  branchName: string | null;
  isActive: boolean;
  roles: string[];
};

export type LoyaltyRule = {
  id: string;
  code: string;
  name: string;
  kind: string;
  pointsPerScan: number;
  stampsPerScan: number;
  visitsPerScan: number;
  pointsPerCurrencyUnit: number;
  minSpend: number | null;
  maxPerDay: number | null;
  priority: number;
  isActive: boolean;
};

export type Reward = {
  id: string;
  name: string;
  description: string | null;
  costPoints: number;
  costStamps: number;
  status: string;
  inventoryCount: number | null;
  perCustomerLimit: number | null;
};

export type LoyaltyProgram = {
  id: string;
  name: string;
  description: string | null;
  type: string;
  status: string;
  isDefault: boolean;
  stampGoal: number;
  brandColorHex: string;
  termsUrl: string | null;
  pointsExpiryDays: number | null;
  rules: LoyaltyRule[];
  rewards: Reward[];
  createdAt: string;
};

export type CustomerCard = {
  id: string;
  cardNumber: string;
  loyaltyProgramId: string;
  loyaltyProgramName: string;
  status: string;
  pointsBalance: number;
  stampsBalance: number;
  visitsCount: number;
  issuedAt: string;
  lastScanAt: string | null;
};

export type Customer = {
  id: string;
  fullName: string;
  phone: string;
  email: string | null;
  dateOfBirth: string | null;
  gender: string | null;
  notes: string | null;
  isActive: boolean;
  selfEnrolled: boolean;
  lastVisitAt: string | null;
  createdAt: string;
  cards: CustomerCard[];
};

export type LedgerEntry = {
  id: string;
  customerCardId: string;
  type: string;
  pointsDelta: number;
  stampsDelta: number;
  visitsDelta: number;
  pointsBalanceAfter: number;
  stampsBalanceAfter: number;
  reference: string | null;
  note: string | null;
  occurredAt: string;
  reversalOfTransactionId: string | null;
};

export type ScannerCard = {
  customerCardId: string;
  cardNumber: string;
  customerName: string;
  customerPhone: string | null;
  programId: string;
  programName: string;
  programType: string;
  stampGoal: number;
  pointsBalance: number;
  stampsBalance: number;
  visitsCount: number;
  lastScanAt: string | null;
  isActive: boolean;
  redeemableRewards: {
    id: string;
    name: string;
    costPoints: number;
    costStamps: number;
    isAffordable: boolean;
  }[];
};

export type OperationResult = {
  transactionId: string;
  cardNumber: string;
  pointsDelta: number;
  stampsDelta: number;
  visitsDelta: number;
  pointsBalance: number;
  stampsBalance: number;
  visitsCount: number;
  stampGoal: number;
  rewardReady: boolean;
  rewardRedemptionId: string | null;
  redemptionCode: string | null;
  occurredAt: string;
  isReplay: boolean;
};

export type PublicProgram = {
  tenantSlug: string;
  businessName: string;
  brandName: string;
  brandColorHex: string;
  accentColorHex: string;
  logoUrl: string | null;
  programName: string;
  programDescription: string | null;
  programType: string;
  stampGoal: number;
  allowSelfEnrollment: boolean;
  language: string;
};

export type EnrollResult = {
  cardNumber: string;
  customerName: string;
  programName: string;
  qrToken: string | null;
  qrTokenExpiresAt: string | null;
  googleWalletSaveUrl: string | null;
  appleWalletPassUrl: string | null;
};
