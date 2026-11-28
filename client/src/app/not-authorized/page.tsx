import type { Metadata } from "next";
import { NotAuthorized } from "@/components/site/NotAuthorized";

export const metadata: Metadata = {
  title: "No access | Adnan Bin Farook",
  robots: { index: false, follow: false },
};

/** The proxy shows this page, at the address the visitor asked for, when a signed-in account may not open it. */
export default function NotAuthorizedPage() {
  return <NotAuthorized />;
}
