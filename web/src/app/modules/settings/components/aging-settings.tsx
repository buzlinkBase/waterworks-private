import { useState } from "react";
import { Card, Form, Input } from "antd";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import httpClient from "@onepunch/core/http/http-client";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import { SETTINGS_EDIT } from "../models/settings.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "aging/buckets");
const AGING_KEY = ["waterworks", "aging"];

/** The ages the Aging page groups unpaid charges by. */
export function AgingSettings() {
  const client = useQueryClient();
  const canEdit = useHasPermission(SETTINGS_EDIT);
  const { data } = useQuery({ queryKey: [...AGING_KEY, "buckets"], queryFn: () => httpClient.getUnwrapped<{ boundaries: string }>(ENDPOINT) });
  const save = useMutation({
    mutationFn: (boundaries: string) => httpClient.putUnwrapped(ENDPOINT, { boundaries }),
    onSuccess: () => client.invalidateQueries({ queryKey: AGING_KEY }),
  });
  const [draft, setDraft] = useState<string | null>(null);
  if (!data) return <Card size="small" title="Aging" loading />;
  return (
    <Form layout="vertical" disabled={!canEdit}>
      <Card size="small" title="Aging">
        <div className="form-grid-2">
          <Form.Item label="Age groups (days)" tooltip="Where one group ends and the next begins, separated by commas. 30, 60, 90 gives 0–30, 31–60, 61–90 and over 90 days.">
            <Input placeholder="30, 60, 90" value={draft ?? data.boundaries} onChange={(e) => setDraft(e.target.value)} />
          </Form.Item>
        </div>
      </Card>
      {canEdit && <Button className="mt-4" type="primary" disabled={!draft?.trim()} loading={save.isPending} onClick={async () => { await save.mutateAsync(draft!); setDraft(null); }}>Save</Button>}
    </Form>
  );
}
