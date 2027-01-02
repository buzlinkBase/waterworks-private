import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { DiscountType, DiscountTypeRequest, Enrollment, EnrollmentPage, EnrollmentQuery } from "../models/discount.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "discounts");

export const discountApi = {
  types: () => httpClient.getUnwrapped<DiscountType[]>(`${ENDPOINT}/types`),
  createType: (body: DiscountTypeRequest) => httpClient.postUnwrapped<DiscountType>(`${ENDPOINT}/types`, body),
  updateType: (id: string, body: DiscountTypeRequest) => httpClient.putUnwrapped<DiscountType>(`${ENDPOINT}/types/${id}`, body),
  enrollments: (params: EnrollmentQuery) => httpClient.getUnwrapped<EnrollmentPage>(`${ENDPOINT}/enrollments`, { params }),
  enroll: (body: { consumerId: string; discountTypeId: string; documentsReceived: string[]; notes: string | null; idNumber: string | null; beneficiaryName: string | null; vatExempt: boolean | null }) =>
    httpClient.postUnwrapped<Enrollment>(`${ENDPOINT}/enrollments`, body),
  setDocuments: (id: string, documents: string[]) => httpClient.putUnwrapped<Enrollment>(`${ENDPOINT}/enrollments/${id}/documents`, { documents }),
  setDetails: (id: string, body: { idNumber: string | null; beneficiaryName: string | null; vatExempt: boolean | null }) => httpClient.putUnwrapped<Enrollment>(`${ENDPOINT}/enrollments/${id}/details`, body),
  approve: (id: string, body: { validFrom: string | null; validTo: string | null; note: string | null }) => httpClient.postUnwrapped<Enrollment>(`${ENDPOINT}/enrollments/${id}/approve`, body),
  reject: (id: string, reason: string) => httpClient.postUnwrapped<Enrollment>(`${ENDPOINT}/enrollments/${id}/reject`, { reason }),
  revoke: (id: string, reason: string) => httpClient.postUnwrapped<Enrollment>(`${ENDPOINT}/enrollments/${id}/revoke`, { reason }),
  renew: (id: string, validTo: string | null) => httpClient.postUnwrapped<Enrollment>(`${ENDPOINT}/enrollments/${id}/renew`, { validTo }),
};
