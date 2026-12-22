import { Alert, Form, Input } from "antd";

/** The preset being edited: its title and the line shown beside it in the picker. */
export interface PresetDraft { id?: string; title: string; description: string; sortOrder: number }

/** The two fields a preset has beyond the charge it fills in. Shown first when a preset is being edited. */
export function PresetFields({ draft, onChange }: { draft: PresetDraft; onChange: (draft: PresetDraft) => void }) {
  return (
    <>
      <Alert className="mb-4" type="info" showIcon message="You are editing a preset. It only fills the form when someone adds a charge; nothing is billed from it." />
      <Form.Item label="Preset title" extra="What people pick from the list.">
        <Input maxLength={100} placeholder="Monthly late fee" value={draft.title} onChange={(e) => onChange({ ...draft, title: e.target.value })} />
      </Form.Item>
      <Form.Item label="About it" extra="One line shown beside the title.">
        <Input maxLength={300} placeholder="2% of what is unpaid, after 5 days' grace" value={draft.description} onChange={(e) => onChange({ ...draft, description: e.target.value })} />
      </Form.Item>
    </>
  );
}
