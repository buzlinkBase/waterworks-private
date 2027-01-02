import { Form, Select } from "antd";

interface Props {
  /** What the discount type says; undefined while it is not known. */
  byDiscount?: boolean;
  /** Null follows the discount type. */
  value: boolean | null;
  onChange: (value: boolean | null) => void;
}

/** Whether this consumer pays E-VAT while they are given the discount. */
export function VatChoice({ byDiscount, value, onChange }: Props) {
  const says = byDiscount === undefined ? "" : byDiscount ? " (not charged)" : " (charged)";
  return (
    <Form.Item label="E-VAT" extra="Only while the discount is given. A consumer marked VAT exempt never pays it.">
      <Select value={value === null ? "discount" : value ? "exempt" : "charged"} onChange={(v) => onChange(v === "discount" ? null : v === "exempt")}
        options={[{ value: "discount", label: `As the discount says${says}` }, { value: "exempt", label: "Not charged" }, { value: "charged", label: "Charged" }]} />
    </Form.Item>
  );
}
