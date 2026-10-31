# Independent Deflate consumer

MIT test-only consumer authored independently of the product implementation. It references published DLLs and can compare an explicitly provided previous OFDRW.NET Imaging assembly. No binary or external library is included here.

Source `/tmp/ofdrw-env42.sh` in the managed test environment, explicitly keep `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and the existing CLI Home, then run:

```sh
python3 tests/reference/deflate_consumer/run.py --project /absolute/source --published /absolute/publish --old-imaging /explicit/previous/Ofdrw.Imaging.dll --dotnet /absolute/dotnet --output /fresh/output
```

The runner compiles once, executes under separate new/old app bases, verifies each actually loaded assembly SHA, and checks old TIFF pixel/dimension/work counts, new fixtures, malformed streams, independently constructed streams and exact/minus-one work budgets. The previous DLL is a regression reference only; production does not depend on it. Local recovery evidence identifies commit e3c85a0 and SHA b3a17b68dc1049ff6c3aac866b0ae28e8f01712692154d2e2c28a3388e6dc591 for that owned MIT assembly.
