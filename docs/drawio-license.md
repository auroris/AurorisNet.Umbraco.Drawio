# draw.io's license

The Selfhosted package bundles draw.io under the Apache License 2.0. That license is "perpetual" and "irrevocable" (section 2), so a release that came with it stays free to use and pass on, whatever license draw.io chooses later.

`external/drawio-LICENSE` is the accepted copy, taken from draw.io 33.0.9. If draw.io changes or removes its `LICENSE` file, the project stops following it until someone checks in:

- The **draw.io fork** workflow leaves the fork where it is and opens an issue here.
- CI fails, so Dependabot's pull request does not merge.
- The **Release** workflow stops before it packs.

Only that file counts. The base package is outside the check, because browsers load its editor from `diagrams.net`.

## When the license changes

Read the new license. To stay on the last free release, change nothing: the package keeps that release and its license. draw.io fixes vulnerabilities in its newest release only, so later fixes do not arrive.

To accept the new license:

1. Press **Sync fork** in the [fork](https://github.com/auroris/drawio).
2. In one commit, move `external/drawio` to the new release and copy its `LICENSE` over `external/drawio-LICENSE`:

   ```powershell
   git -C external/drawio fetch --depth 1 https://github.com/jgraph/drawio.git tag v34.0.0
   git -C external/drawio checkout v34.0.0
   Copy-Item external/drawio/LICENSE external/drawio-LICENSE
   ```

3. Finish the update as in [Updating draw.io](developing.md#updating-drawio), and name the new license in `THIRD-PARTY-NOTICES.md`.

Otherwise leave **Sync fork** alone, because it skips the check.

## The fork

`external/drawio` comes from [auroris/drawio](https://github.com/auroris/drawio), a fork that keeps the source if draw.io deletes, hides or rewrites its repository. Each Sunday the **draw.io fork** workflow of this repository moves the fork to draw.io's newest release. Leave Actions off in the fork, so that draw.io's own workflows do not run.

The workflow writes to the fork with a deploy key, kept in the secret `DRAWIO_FORK_KEY`. To replace the key:

```powershell
ssh-keygen -t ed25519 -C drawio-fork -f drawio-fork   # Press Enter twice for no passphrase
gh repo deploy-key add drawio-fork.pub --repo auroris/drawio --title "AurorisNet.Umbraco.Drawio" --allow-write
Get-Content drawio-fork -Raw | gh secret set DRAWIO_FORK_KEY --repo auroris/AurorisNet.Umbraco.Drawio
Remove-Item drawio-fork, drawio-fork.pub
```
