import { notification } from "antd";
import axiosInstance from "@onepunch/core/http/axios.instance";

interface Options {
  /** Save under this name instead of opening in a new tab (spreadsheets). */
  download?: string;
  /** Sent with a POST, for a file made from a long list of choices. */
  body?: unknown;
}

/**
 * Fetches a file the API protects (it needs the sign-in) and opens it: a PDF in a new tab, ready to print,
 * or a spreadsheet as a download. The API's own explanation is shown when it refuses.
 */
export async function openFile(url: string, options: Options = {}): Promise<void> {
  try {
    // The reason is shown below from the response body, so the shared error toast is skipped.
    const config = { responseType: "blob", _skipErrorNotification: true } as never;
    const response = options.body === undefined ? await axiosInstance.get<Blob>(url, config) : await axiosInstance.post<Blob>(url, options.body, config);
    const objectUrl = URL.createObjectURL(response.data);
    if (options.download) {
      const link = document.createElement("a");
      link.href = objectUrl;
      link.download = options.download;
      link.click();
    } else {
      window.open(objectUrl, "_blank");
    }
    setTimeout(() => URL.revokeObjectURL(objectUrl), 60_000);
  } catch (error) {
    notification.error({ message: "Couldn't open the file", description: await reasonOf(error) });
  }
}

async function reasonOf(error: unknown): Promise<string> {
  const body = (error as { response?: { data?: unknown } }).response?.data;
  if (body instanceof Blob) {
    try {
      const json = JSON.parse(await body.text()) as { data?: { detail?: string } };
      if (json.data?.detail) return json.data.detail;
    } catch {
      // not JSON: fall through
    }
  }
  return "Please try again.";
}
