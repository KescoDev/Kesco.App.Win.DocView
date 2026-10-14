// Synthetic termination without a managed throw. Validates external capture only.
await Task.Delay(TimeSpan.FromSeconds(args.Length == 0 ? 4 : int.Parse(args[0])));
Environment.Exit(unchecked((int)0x8013150A));
