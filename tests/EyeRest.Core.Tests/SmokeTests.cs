using EyeRest.Contracts;
public class SmokeTests { [Fact] public void Defaults_are_valid() => Assert.Empty(new AppSettings().Validate()); }
