import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { discountApi } from "../services/discount.api";
import type { DiscountTypeRequest, EnrollmentQuery } from "../models/discount.model";

export const DISCOUNT_KEY = ["waterworks", "discounts"] as const;

export const useDiscountTypes = () => useQuery({ queryKey: [...DISCOUNT_KEY, "types"], queryFn: discountApi.types });
export const useEnrollments = (query: EnrollmentQuery) =>
  useQuery({ queryKey: [...DISCOUNT_KEY, "enrollments", query], queryFn: () => discountApi.enrollments(query), placeholderData: keepPreviousData });

function useDiscountMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: run, onSuccess: () => void queryClient.invalidateQueries({ queryKey: DISCOUNT_KEY }) });
}

export const useSaveType = () => useDiscountMutation((v: { id?: string; body: DiscountTypeRequest }) => (v.id ? discountApi.updateType(v.id, v.body) : discountApi.createType(v.body)));
export const useEnroll = () => useDiscountMutation(discountApi.enroll);
export const useSetDocuments = () => useDiscountMutation((v: { id: string; documents: string[] }) => discountApi.setDocuments(v.id, v.documents));
export const useApprove = () => useDiscountMutation((v: { id: string; validFrom: string | null; validTo: string | null; note: string | null }) => discountApi.approve(v.id, v));
export const useReject = () => useDiscountMutation((v: { id: string; reason: string }) => discountApi.reject(v.id, v.reason));
export const useRevoke = () => useDiscountMutation((v: { id: string; reason: string }) => discountApi.revoke(v.id, v.reason));
export const useRenew = () => useDiscountMutation((v: { id: string; validTo: string | null }) => discountApi.renew(v.id, v.validTo));
