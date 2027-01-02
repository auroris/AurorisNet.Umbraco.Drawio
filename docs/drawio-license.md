# draw.io's license

The Selfhosted package bundles draw.io, which is free to use and pass on under the Apache License 2.0. draw.io can change the license of its next release. This page records the terms the project accepted, and keeps the package on the last release under those terms if they change.

## The accepted terms

| | |
|---|---|
| Recorded | January 1, 2027, with draw.io 33.0.9, commit `cdf72adce764bcc945fab900b1213df3013418ec` |
| Code | Apache License 2.0 |
| Icon sets, shapes and stencils | Free to use, except in Atlassian products and products for the Atlassian marketplace |
| Diagram templates | Creative Commons Attribution 4.0 |
| `js/libavoid-js` | GNU Lesser General Public License 2.1 |
| Name and logo | No use that suggests an affiliation with draw.io |

[`external/drawio-terms`](../external/drawio-terms) holds the files these come from, unchanged: draw.io's `README.md` and its license files.

The Apache license grants its rights for good ("perpetual" and "irrevocable", section 2). A later license applies to later releases, so a release that came under the Apache license stays free to use, change and pass on, with its license and notices.

draw.io's README has called its public repository "a test version of draw.io, for evaluating draw.io and trying it out" since October 2026, and points to a paid version for production. The project reads that as follows, which is not legal advice:

- It leaves the license as it was. The `LICENSE` file has no term about testing or production, and the README names that license for the source code.
- It says who the public version is meant for. That version can lack features and help that come with the paid one.
- It shows where draw.io is heading, which is why the README is part of the accepted terms.

draw.io has changed its license before. In November and December 2024 its repository carried a "JGraph License 2.0", which barred one company and every integration with Confluence or Jira.

## How a new draw.io gets in

| Route | License check |
|---|---|
| The fork takes a new release | The **draw.io fork** workflow, before it pushes |
| Dependabot or a person moves `external/drawio` | CI, which has to pass before Dependabot's pull request merges |
| A release of the packages | The **Release** workflow, before it packs, also when it skips the tests |
| A site updates the Selfhosted package | None needed, because each version carries the draw.io it was released with |
| A site uses the base package | None. Browsers load the newest draw.io from `diagrams.net`, under draw.io's terms for that service |
| A site serves its own copy through `Drawio:WebRoot` | None. The site chose the copy |

[`scripts/Test-DrawioLicense.ps1`](../scripts/Test-DrawioLicense.ps1) compares the terms. It reads the README and every license, notice or copying file, and fails on any change of wording, a new file or a missing one. It leaves out spacing and the README's list of supported browsers. It does not read the license comments inside scripts, so a library that draw.io bundles under another license shows only when draw.io adds a license file or changes its README.

## When the terms change

1. Stay on the draw.io release that `main` has. Close Dependabot's pull request. Nothing has to be undone, because the fork and the package still have the last accepted release.
2. Read what changed. The issue or the failed check lists the sentences.
3. If the terms are still fine, the owner accepts them. Commit the folder that this adds to `external/drawio-terms`, update the table above, and run the **draw.io fork** workflow. The update itself then goes as in [Updating draw.io](developing.md#updating-drawio).

   ```powershell
   git clone --depth 1 --branch v34.0.0 https://github.com/jgraph/drawio.git ../drawio-new
   ./scripts/Test-DrawioLicense.ps1 -Source ../drawio-new -Accept
   ```

4. If they are not fine, keep the last accepted release:
   - Keep `external/drawio`, its license files and `THIRD-PARTY-NOTICES.md` as they are. The package carries them.
   - Ignore every version of `external/drawio` in `.github/dependabot.yml`.
   - Leave **Sync fork** on GitHub alone. It takes draw.io's changes without this check, though CI and the **Release** workflow still stop them.

Staying has a price. draw.io fixes vulnerabilities in its newest release only, so later fixes do not arrive. A fix that draw.io publishes under the new license is not free to copy either. The editor opens files in a signed-in user's browser, so look at each draw.io advisory and decide whether to write a fix, switch the editor off or move to another one.

## The fork

`external/drawio` comes from a fork of [jgraph/drawio](https://github.com/jgraph/drawio) on the owner's account, so the package can still be built if draw.io's repository is deleted, made private or rewritten. GitHub keeps a public fork in each of these cases. Releases on nuget.org keep their copy of draw.io too.

Each Sunday the **draw.io fork** workflow of this repository moves the fork's `dev` branch to draw.io's newest release and adds its tag, which is what Dependabot reads. It only moves forward. If draw.io changes its terms, the fork stays where it is and an issue opens here, once for each new set of terms.

The workflow runs here because GitHub switches off scheduled workflows in a fork, and a workflow file there would make the fork differ from draw.io. Leave Actions off in the fork, so that draw.io's own workflows do not run.

To set it up, with the [GitHub CLI](https://cli.github.com) in PowerShell:

```powershell
gh repo fork jgraph/drawio --clone=false
ssh-keygen -t ed25519 -C drawio-fork -f drawio-fork   # Press Enter twice for no passphrase
gh repo deploy-key add drawio-fork.pub --repo auroris/drawio --title "AurorisNet.Umbraco.Drawio" --allow-write
Get-Content drawio-fork -Raw | gh secret set DRAWIO_FORK_KEY --repo auroris/AurorisNet.Umbraco.Drawio
Remove-Item drawio-fork, drawio-fork.pub
```

The key can write to the fork and nothing else. Then name the fork in `.gitmodules`, run `git submodule sync`, and start the workflow once. While `.gitmodules` still names draw.io's own repository, the workflow only checks the newest release's terms.
