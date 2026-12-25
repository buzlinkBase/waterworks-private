import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type {
  ClassificationDto, ClassificationRequest, FeeTypeDto, FeeTypeRequest, MeterBrandDto, MeterBrandRequest, PaymentAppDto, PaymentAppRequest,
} from "../models/master-data.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "masterdata");

export const masterDataApi = {
  classifications: () => httpClient.getUnwrapped<ClassificationDto[]>(`${ENDPOINT}/classifications`),
  saveClassification: (id: string | null, body: ClassificationRequest) =>
    id ? httpClient.putUnwrapped<ClassificationDto>(`${ENDPOINT}/classifications/${id}`, body) : httpClient.postUnwrapped<ClassificationDto>(`${ENDPOINT}/classifications`, body),

  meterBrands: () => httpClient.getUnwrapped<MeterBrandDto[]>(`${ENDPOINT}/meter-brands`),
  saveMeterBrand: (id: string | null, body: MeterBrandRequest) =>
    id ? httpClient.putUnwrapped<MeterBrandDto>(`${ENDPOINT}/meter-brands/${id}`, body) : httpClient.postUnwrapped<MeterBrandDto>(`${ENDPOINT}/meter-brands`, body),

  feeTypes: () => httpClient.getUnwrapped<FeeTypeDto[]>(`${ENDPOINT}/fee-types`),
  saveFeeType: (id: string | null, body: FeeTypeRequest) =>
    id ? httpClient.putUnwrapped<FeeTypeDto>(`${ENDPOINT}/fee-types/${id}`, body) : httpClient.postUnwrapped<FeeTypeDto>(`${ENDPOINT}/fee-types`, body),

  paymentApps: () => httpClient.getUnwrapped<PaymentAppDto[]>(`${ENDPOINT}/payment-apps`),
  savePaymentApp: (id: string | null, body: PaymentAppRequest) =>
    id ? httpClient.putUnwrapped<PaymentAppDto>(`${ENDPOINT}/payment-apps/${id}`, body) : httpClient.postUnwrapped<PaymentAppDto>(`${ENDPOINT}/payment-apps`, body),
};
