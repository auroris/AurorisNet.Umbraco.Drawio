# Developing

Requires the .NET 10 SDK (`global.json`), Node.js (built-in test runner, no npm packages), and the `external/drawio` submodule for the Selfhosted project.

```powershell
git submodule update --init --depth 1
dotnet build -c Release
node --test "tests/backoffice/*.test.mjs"
dotnet test --project tests/AurorisNet.Umbraco.Drawio.Tests -c Release
dotnet test --project tests/AurorisNet.Umbraco.Drawio.Tests -c Release -p:UmbracoVersion=17.0.0

# Pack and verify both packages (0.0.0-dev)
dotnet pack src/AurorisNet.Umbraco.Drawio.csproj -c Release -o artifacts/packages
dotnet pack selfhosted/AurorisNet.Umbraco.Drawio.Selfhosted.csproj -c Release -o artifacts/packages
pwsh scripts/Test-Packages.ps1 -Version 0.0.0-dev

# End-to-end Chrome editor tests (add -WithApplicationVirtualPathFix for virtual-path checks)
pwsh scripts/Test-Editors.ps1 -Version 0.0.0-dev

# The draw.io license check and the fork's update (Pester 5)
Invoke-Pester scripts
```

## Notes

- Run the full matrix across `UmbracoReleases` in `Directory.Build.props` locally; CI tests one release and treats warnings as errors.
- `Test-Editors.ps1` requires Google Chrome; the hosted test needs internet access and a display (`Xvfb` in CI), while the self-hosted test blocks external traffic.

## Updating draw.io

A new release has to come under the license terms the project accepted. CI and the **Release** workflow stop any other. See [draw.io's license](drawio-license.md).

Upstream fixes vulnerabilities in its newest release only. Its one branch is `dev`, which gets a tagged commit for each release and now and then a commit of its own, so check out a tag. The submodule comes from the project's [fork](drawio-license.md#the-fork), which the **draw.io fork** workflow brings up to draw.io's newest release each Sunday. Start it by hand to have a release sooner.

```powershell
git -C external/drawio fetch --depth 1 origin tag v33.0.9
git -C external/drawio checkout v33.0.9
```

1. Name the release and its commit in `THIRD-PARTY-NOTICES.md`. `Test-Packages.ps1` compares both with the submodule.
2. Run `./scripts/Test-DrawioLicense.ps1`. If it fails, stop and follow [When the terms change](drawio-license.md#when-the-terms-change).
3. Read draw.io's `ChangeLog` and `README.md` for changes to embed mode or the supported browsers.
4. Look for new URL parameters that choose a server or a key (`urlParams[` in `src/main/webapp/js/diagramly`) and add them to `DrawioScripts.ServerParameters`.
5. Run the editor tests. They cover the parts of draw.io that the packages depend on: embed messages, export, libraries, plugins and the two configuration scripts.

Dependabot opens a pull request when `dev` has a newer tagged release, and skips the commits without a tag. It leaves out a new major version until the `ignore` rule in `.github/dependabot.yml` is raised. Its pull request fails on the notice until someone has taken the steps above on its branch. The merge writes no release record, because the release scripts know NuGet and npm updates only. Start the **Release** workflow afterwards.

## Releases

Both packages share one `MAJOR.MINOR.PATCH` version. See the shared [release guide](https://github.com/auroris/AurorisNet.Build/blob/main/docs/releasing.md).
