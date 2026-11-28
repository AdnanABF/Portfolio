import { StatusLink, StatusPage } from "./StatusPage";

/**
 * For a signed-in visitor who opened a page their account may not see (for example the admin area, or the members
 * page for an admin who is not the owner). Someone who is not signed in is sent to the sign-in page instead.
 */
export function NotAuthorized() {
  return (
    <StatusPage
      code="403"
      accent="coral"
      title="You don't have access to this page"
      message="You are signed in, but your account is not allowed to see this page. If you think it should be, contact the site owner."
    >
      <StatusLink href="/">Back to the home page</StatusLink>
      <StatusLink href="/account" secondary>
        My account
      </StatusLink>
    </StatusPage>
  );
}
