import { ListLowStockQueryDto } from '../stock/stock-api.model';

/**
 * Polica (#21): types for /api/dashboard (DashboardController.cs).
 * Each type mirrors one backend class; the comment names it.
 */

/** The figure cards of both dashboards. Corresponds to: DashboardCardsDto.cs */
export interface DashboardCardsDto {
  /** Σ quantity × average cost (KM) */
  stockValue: number;
  firstLevelBatchCount: number;
  secondLevelBatchCount: number;
  /** Σ quantity × average cost of expired stock (KM) */
  expiredStockValue: number;
  expiredBatchCount: number;
  /** Sent or PartiallyReceived */
  openPurchaseOrderCount: number;
  /** Requested, Approved or Shipped */
  transfersInProgressCount: number;
}

/** One bar of the chart. Corresponds to: MonthlyLossDto (MonthlyLossBuckets.cs) */
export interface MonthlyLossDto {
  /** first day of the month, "yyyy-MM-01" */
  month: string;
  /** KM; 0 for a month without write-offs */
  loss: number;
}

/** One row of the chain dashboard's pharmacy table. Corresponds to: ChainDashboardPharmacyRowDto */
export interface ChainDashboardPharmacyRowDto {
  pharmacyId: number;
  pharmacyName: string;
  isActive: boolean;
  stockValue: number;
  lossThisMonth: number;
}

/** Response of GET /api/dashboard/chain. Corresponds to: GetChainDashboardQueryDto.cs */
export interface GetChainDashboardQueryDto {
  cards: DashboardCardsDto;
  /** 12 months, oldest first */
  lossByMonth: MonthlyLossDto[];
  lossThisMonth: number;
  pharmacies: ChainDashboardPharmacyRowDto[];
}

/** The to-do panel. Corresponds to: PharmacyToDoDto */
export interface PharmacyToDoDto {
  pendingWriteOffCount: number;
  transfersAwaitingApprovalCount: number;
  incomingShipmentCount: number;
  purchaseOrdersAwaitingReceiptCount: number;
}

/** Response of GET /api/dashboard/pharmacy. Corresponds to: GetPharmacyDashboardQueryDto.cs */
export interface GetPharmacyDashboardQueryDto {
  pharmacyId: number;
  pharmacyName: string;
  cards: DashboardCardsDto;
  toDo: PharmacyToDoDto;
  lowStockCount: number;
  /** at most 5, the biggest shortage first */
  lowStockTop: ListLowStockQueryDto[];
}
