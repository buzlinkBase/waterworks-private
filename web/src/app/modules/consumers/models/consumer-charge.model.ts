/** A charge set for one consumer: an installment, a promissory note. `billed` is how many posted bills have carried it. */
export interface ConsumerCharge {
  id: string; consumerId: string; name: string; amount: number; bills: number | null; billed: number; startDate: string; isActive: boolean; notes: string | null;
}

export interface ConsumerChargeRequest { consumerId: string; name: string; amount: number; bills: number | null; startDate: string; notes: string | null }
