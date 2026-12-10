using RavensPort.Core.Vault;

namespace RavensPort.SystemTests;

/// <summary>
/// What this suite needs from the environment, and the guard that stops it running anywhere it
/// should not.
///
/// The token is read from the environment and never from a file, an argument, or a constant: it is
/// a bearer credential for every Proton Pass vault it has been granted, and the two places it must
/// not end up are the repository and a shell history. CI holds it as a secret; a developer exports
/// it for one run.
///
/// <see cref="Acknowledgement"/> exists because the danger here is not the token, it is the vault.
/// This suite deletes every RavensPort item it finds before it starts, because "the vault is empty
/// at startup" is the first thing it is asserting. Run it against the wrong account and it destroys
/// the credentials, routes and funnels of a working install. A token alone is too easy to have
/// lying around in a shell; a second variable that spells out what is about to happen is not.
/// </summary>
internal static class SystemTestEnvironment
{
    /// <summary>
    /// A Proton Pass personal access token (<c>pst_…::…</c>), granted the editor role on the test
    /// vault and nothing else.
    ///
    /// Not <c>PROTON_PASS_PERSONAL_ACCESS_TOKEN</c>, the name pass-cli itself reads: every pass-cli
    /// child inherits this process's environment, and a token sitting there would sign in every
    /// command on its own and bypass the session this suite is meant to exercise. The suite hands it
    /// to exactly one process, the <c>login</c>, under pass-cli's name.
    /// </summary>
    public const string TokenVariable = "RAVENSPORT_SYSTEM_TEST_PASS_TOKEN";

    /// <summary>
    /// Must be set to exactly <c>i-understand-this-erases-the-ravensport-vault</c>. Deliberately
    /// long, deliberately unpleasant to type, and deliberately not a boolean: nobody sets this by
    /// reflex, which is the entire point.
    /// </summary>
    public const string AcknowledgementVariable = "RAVENSPORT_SYSTEM_TEST_ACK";

    public const string AcknowledgementValue = "i-understand-this-erases-the-ravensport-vault";

    /// <summary>
    /// Where the client-credentials grant goes. Beeceptor's shared OAuth sandbox by default, which
    /// needs no signup and answers a real token response.
    ///
    /// Overridable because it is the one thing in this suite that reaches outside the machine. A
    /// shared public sandbox can rate-limit, change, or be down, and none of those are this
    /// product being broken -- pointing this at a local stub is how a run stops depending on it.
    /// </summary>
    public const string OAuthEndpointVariable = "RAVENSPORT_SYSTEM_TEST_OAUTH_TOKEN_ENDPOINT";

    public const string DefaultOAuthTokenEndpoint =
        "https://oauth-mock.mock.beeceptor.com/oauth/token/github";

    public static string OAuthTokenEndpoint
    {
        get
        {
            var configured = Get(OAuthEndpointVariable);
            return string.IsNullOrWhiteSpace(configured) ? DefaultOAuthTokenEndpoint : configured;
        }
    }

    /// <summary>
    /// The vault to use, when it is not called <see cref="VaultConstants.VaultName"/>.
    ///
    /// Only consulted to re-stamp a vault that has lost its Config item. In normal operation the
    /// provider finds its vault by that stamp rather than by name -- which is why a vault called
    /// anything at all works until the stamp goes, and why the failure then reads "there is no
    /// vault called 'RavensPort'" on an account whose vault is called something else.
    /// </summary>
    public const string VaultNameVariable = "RAVENSPORT_SYSTEM_TEST_VAULT";

    public static string VaultName
    {
        get
        {
            var configured = Get(VaultNameVariable);
            return string.IsNullOrWhiteSpace(configured) ? VaultConstants.VaultName : configured;
        }
    }

    /// <summary>
    /// One personal access token and the vault it reaches. More than one may be configured.
    /// </summary>
    public sealed record Account(string Token, string VaultName, string Label, int Index);

    /// <summary>
    /// Every account configured, in the order they are numbered.
    ///
    /// The unsuffixed pair is the first; <c>_2</c>, <c>_3</c> and so on follow. Spreading runs over
    /// more than one exists for a single reason: password managers rate-limit writes per account,
    /// and a pass of this suite spends a couple of dozen, so consecutive runs against one account
    /// can run out. Two accounts halve the rate any one of them sees. Proton does not publish its
    /// limits, so whether one is enough is something the CI log will show.
    /// </summary>
    public static IReadOnlyList<Account> Accounts
    {
        get
        {
            var accounts = new List<Account>();

            for (var index = 1; ; index++)
            {
                var suffix = index == 1 ? "" : $"_{index}";
                var token = Get(TokenVariable + suffix);

                // Numbering has to be contiguous. Stopping at the first gap is what keeps a typo in
                // RAVENSPORT_SYSTEM_TEST_PASS_TOKEN_3 from silently meaning "there is no third account".
                if (string.IsNullOrWhiteSpace(token)) break;

                var vault = Get(VaultNameVariable + suffix);
                accounts.Add(new Account(
                    token,
                    string.IsNullOrWhiteSpace(vault) ? VaultConstants.VaultName : vault,
                    $"account {index}",
                    index));
            }

            return accounts;
        }
    }

    public static string? Token => Get(TokenVariable);

    private static string? Acknowledgement => Get(AcknowledgementVariable);

    /// <summary>
    /// Why the suite cannot run, in a sentence the person who tried can act on, or null when it can.
    ///
    /// Returned rather than thrown so the fact attribute can turn it into a Skip reason. A skipped
    /// test says "this did not run"; a passing one that quietly returned early says "this is fine",
    /// and for a suite whose whole job is to prove the product works, those must not look alike.
    /// </summary>
    public static string? WhyUnavailable()
    {
        if (string.IsNullOrWhiteSpace(Token))
        {
            return $"{TokenVariable} is not set. This suite needs a Proton Pass personal access token "
                   + "granted the editor role on a throwaway vault and on nothing else -- the token's "
                   + "grants are what decide which vault is touched.";
        }

        if (!string.Equals(Acknowledgement, AcknowledgementValue, StringComparison.Ordinal))
        {
            return $"{AcknowledgementVariable} is not set to '{AcknowledgementValue}'. This suite "
                   + "erases every RavensPort item in the vault the token can reach, because it "
                   + "asserts the vault starts empty. Set it only when the token points at an "
                   + "account you are willing to lose.";
        }

        return null;
    }

    private static string? Get(string name) => Environment.GetEnvironmentVariable(name);
}

/// <summary>
/// A <see cref="FactAttribute"/> that skips rather than fails when the environment is not set up.
///
/// The reason is set in the constructor, which xUnit reads at discovery, so an unconfigured machine
/// reports these as skipped with the explanation attached instead of erroring on a missing token.
/// </summary>
internal sealed class RequiresAccessTokenFactAttribute : FactAttribute
{
    public RequiresAccessTokenFactAttribute()
    {
        if (SystemTestEnvironment.WhyUnavailable() is { } reason)
        {
            Skip = reason;
        }
    }
}
