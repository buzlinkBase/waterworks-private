export interface ClassificationDto { id: string; code: string; name: string; sortOrder: number; isActive: boolean }
export interface MeterBrandDto { id: string; code: string; name: string; isActive: boolean }
export interface PaymentAppDto { id: string; code: string; name: string; sortOrder: number; isActive: boolean }
export interface FeeTypeDto { id: string; code: string; name: string; isDeposit: boolean; sortOrder: number; isActive: boolean }
export type FeeTypeRequest = Omit<FeeTypeDto, "id">;
export interface ClassificationRequest { code: string; name: string; sortOrder: number; isActive: boolean }
export interface PaymentAppRequest { code: string; name: string; sortOrder: number; isActive: boolean }
export interface MeterBrandRequest { code: string; name: string; isActive: boolean }
