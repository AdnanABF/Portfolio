import { AdminVisitsPage } from "@/components/admin/VisitsPage";

// Server wrapper around the client page (see app/admin/page.tsx for why). The page itself lives in
// components/admin/VisitsPage.tsx.
export const instant = false;

export default function Page() {
  return <AdminVisitsPage />;
}
