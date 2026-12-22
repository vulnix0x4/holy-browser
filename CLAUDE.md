# Holy Browser

## Commit and push as we go

Commit each finished change and push it to both GitHub and GitLab without waiting to be asked. Work directly on `master`.

```powershell
git push origin master
git push gitlab master
```

- Run `dotnet run --project tests -c Release` and `node tests/guard.test.mjs` before pushing. For changes to `src/*.cfg` or `src/Firefox.cs`, also run the suite with `-- --firefox`.
- Keep unrelated changes in separate commits.
- Both repositories are public. Check the diff for private data first.
- Confirm that both remotes match local `master` afterwards. If one push fails, say so. Never force-push without asking.
