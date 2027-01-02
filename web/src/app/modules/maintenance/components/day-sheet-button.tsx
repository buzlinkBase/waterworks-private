import { useState } from "react";
import { DatePicker, Form, Modal, Select } from "antd";
import { PrinterOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { Button } from "@onepunch/ui/components/button/button";
import { openFile } from "@/shared/utils/open-file";
import { useCrewChoices } from "../hooks/use-choices";
import { jobApi } from "../services/maintenance.api";

/** The day's jobs on paper, for a crew to take along. */
export function DaySheetButton() {
  const [open, setOpen] = useState(false);
  const [on, setOn] = useState(dayjs());
  const [crewId, setCrewId] = useState<string>();
  const [printing, setPrinting] = useState(false);
  const crews = useCrewChoices(null, open);
  return (
    <>
      <Button icon={<PrinterOutlined />} onClick={() => setOpen(true)}>Day sheet</Button>
      <Modal open={open} title="Print the jobs of a day" okText="Print" onCancel={() => setOpen(false)} okButtonProps={{ loading: printing }}
        onOk={async () => { setPrinting(true); try { await openFile(jobApi.daySheetUrl(on.format("YYYY-MM-DD"), crewId)); } finally { setPrinting(false); } }}>
        <Form layout="vertical">
          <Form.Item label="Day" extra="The jobs scheduled on it that aren't done yet."><DatePicker className="w-full" allowClear={false} format="MMM D, YYYY" value={on} onChange={(v) => v && setOn(v)} /></Form.Item>
          <Form.Item label="Crew"><Select allowClear showSearch optionFilterProp="label" placeholder="Every crew" value={crewId} onChange={setCrewId} options={crews} /></Form.Item>
        </Form>
      </Modal>
    </>
  );
}
