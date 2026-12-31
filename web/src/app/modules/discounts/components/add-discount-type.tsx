import { AddButton } from "@/shared/components/with-add";
import { DiscountModal } from "@/app/modules/charges/components/discount-section";
import { BLANK_DISCOUNT } from "@/app/modules/charges/models/charge.model";

/** The add action of the discount select: the same dialog as Setup → Charges, so a new type is made without leaving the application. */
export function AddDiscountType() {
  return (
    <AddButton permission="waterworks:Discount:Manage" label="Add a discount type"
      dialog={({ open, close }) => open && <DiscountModal editing={{ body: BLANK_DISCOUNT }} onClose={close} />} />
  );
}
