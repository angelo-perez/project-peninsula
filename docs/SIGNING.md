# Code signing

Release builds are signed through [SignPath Foundation](https://signpath.org/), which signs open-source projects for
free with its own certificate. Signed files show **SignPath Foundation** as the publisher, and Windows SmartScreen
stops saying "unknown publisher" (a brand-new file can still need a few downloads before it is fully trusted).

How it fits together:

- `.github/workflows/release.yml` builds on GitHub's runners from a version tag, uploads `Peninsula.exe`, has SignPath
  sign it, builds the installer around the signed exe, then has SignPath sign the installer too.
- The signing steps only run when the repository **variable** `SIGNPATH_ORGANIZATION_ID` is set. Until then releases
  are built unsigned, exactly as before.
- `.signpath/artifact-configuration-app.xml` and `.signpath/artifact-configuration-installer.xml` describe what is in
  each uploaded zip. They are pasted into SignPath once (see below).

## One-time setup

1. **Apply** at <https://signpath.org/apply>. They ask for the repository URL, the license (MIT, OSI-approved), and that
   releases are built from source on a public CI (this repo's release workflow). Projects usually need some
   history and a real description, so expect questions. Free signing also requires the README to carry the
   code-signing policy below.
2. When accepted, SignPath creates an organization. In its web UI:
   1. Add a project with slug `peninsula`, and connect it to this GitHub repository (trusted build system:
      GitHub.com).
   2. Add two artifact configurations, slugs `app` and `installer`, pasting in the two XML files from `.signpath/`.
   3. Use a signing policy with slug `release-signing` (SignPath's default release policy needs a manual approval
      for each signing request, which is what you want: you approve in the SignPath UI after the build starts).
3. In GitHub, under *Settings → Secrets and variables → Actions*:
   - Variable `SIGNPATH_ORGANIZATION_ID`: the organization id from SignPath.
   - Secret `SIGNPATH_API_TOKEN`: an API token of a SignPath user that may submit to the project.
4. Push a tag. The release run pauses at the two signing steps until you approve them in SignPath.

## Things to check on the first signed run

- The action's `output-artifact-directory` should contain the signed file directly (`signed/app/Peninsula.exe`,
  `signed/installer/Peninsula-Setup-*.exe`). If it holds a zip or a subfolder, adjust the two "Use the signed" steps.
- Right-click the installer → *Properties* → *Digital Signatures*: the signature should be listed and valid.
- If a signing policy name or slug differs from the ones above, change them in the workflow.
