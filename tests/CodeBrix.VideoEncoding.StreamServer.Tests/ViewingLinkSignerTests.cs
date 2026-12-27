using System;
using System.Security.Cryptography;
using SilverAssertions;
using Xunit;

namespace CodeBrix.VideoEncoding.StreamServer.Tests;

public sealed class ViewingLinkSignerTests
{
    [Fact]
    public void CreateLink_fills_in_the_path_and_adds_the_token()
    {
        //Arrange
        using ViewingLinkSigner signer = ViewingLinkSigner.Create();

        //Act
        string plain = signer.CreateLink("https://video.example.com/live/{path}", "/yard/cam", TimeSpan.FromHours(1));
        string withQuery = signer.CreateLink("rtsp://host/{path}?a=b", "cam", TimeSpan.FromHours(1));

        //Assert
        plain.Should().StartWith("https://video.example.com/live/yard/cam?token=ey");
        withQuery.Should().StartWith("rtsp://host/cam?a=b&token=ey");
    }

    [Fact]
    public void a_key_can_be_kept_and_used_again()
    {
        //Arrange
        using ViewingLinkSigner first = ViewingLinkSigner.Create();

        //Act
        using ViewingLinkSigner second = ViewingLinkSigner.FromPrivateKey(first.ExportPrivateKey());

        //Assert
        second.PublicKey.Should().Be(first.PublicKey);
        first.PublicKey.Should().NotContain("PRIVATE");
    }

    [Fact]
    public void other_keys_are_refused()
    {
        //Arrange
        using ViewingLinkSigner signer = ViewingLinkSigner.Create();
        using ECDsa large = ECDsa.Create(ECCurve.NamedCurves.nistP384);

        //Act
        Action publicOnly = () => ViewingLinkSigner.FromPrivateKey(signer.PublicKey);
        Action otherCurve = () => ViewingLinkSigner.FromPrivateKey(large.ExportPkcs8PrivateKeyPem());
        Action nonsense = () => ViewingLinkSigner.FromPrivateKey("hello");

        //Assert
        publicOnly.Should().Throw<ArgumentException>();
        otherCurve.Should().Throw<ArgumentException>();
        nonsense.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("../x")]
    [InlineData("a b")]
    public void CreateToken_refuses_impossible_paths(string path)
    {
        //Arrange
        using ViewingLinkSigner signer = ViewingLinkSigner.Create();

        //Act
        Action create = () => signer.CreateToken(path, TimeSpan.FromHours(1));

        //Assert
        create.Should().Throw<ArgumentException>();
    }
}
