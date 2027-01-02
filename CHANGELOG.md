# Changelog

What each release changed for you, newest first. Each line is a commit's summary, linked to its full description and diff.

## 3.0.18 - 2027-01-02

### Features

- Require InternetData 4.11.0: checked downloads, and stricter block conditions ([`48d1e50`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/48d1e50ae3fde927ef0e16e5f12858e20e6e3b1d))
- An empty BlockCondition list now stops the app at startup: leave it unset ([`1915fa4`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/1915fa423daaca5f32478b76639538b02080812a))

## 3.0.17 - 2026-12-30

### Fixes

- Require InternetData 4.10.1: options write as JSON, and an @ past a BaseUrl's host stops the app ([`227f46f`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/227f46f68a25c91ff6ed008a138be4918c2b3f22))

## 3.0.16 - 2026-12-29

### Features

- Require InternetData 4.10.0: read an address with its port, keep secrets out of JSON ([`5f85608`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/5f8560840738133cdd101d9b08a6f26a81c76956))

## 3.0.15 - 2026-12-28

### Features

- Require InternetData 4.9.0: a proxy says how it matched, and five more crawlers are recognized ([`49826ff`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/49826ff29a9291d9dea598db7543d19567fe35c7))

## 3.0.14 - 2026-12-27

### Fixes

- Require InternetData 4.8.1: a BaseUrl with a query stops the app, and four more crawlers are read ([`44387d5`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/44387d5201fd34a49da649caf7cf0894c87d6b2d))

## 3.0.13 - 2026-12-26

### Features

- Require InternetData 4.8.0: a wrong BaseUrl is logged or stops the app, and eight more crawlers are recognized ([`559e61b`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/559e61b2f33663dc7bfbc2150fe1e3287fa48bfd))

### Fixes

- A blocked visitor gets 403 in an app published trimmed, not 500 ([`06927ad`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/06927ad1009fa10303790a230114e018b8772b8b))

## 3.0.12 - 2026-12-25

### Features

- Require InternetData 4.7.0: Lookup.AgentWithheld, and seven more crawlers recognized ([`80e39e3`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/80e39e3138f9bc55e925870a5529253ce0ead263))

## 3.0.11 - 2026-12-24

### Fixes

- Require InternetData 4.6.1: a connection reset mid-answer no longer fails the request ([`f8dfb7a`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/f8dfb7afd8378d68ea6ca6eba262e3f08a4307a5))

## 3.0.10 - 2026-12-24

### Features

- Require InternetData 4.6.0: a refused key and a failed lookup are logged, and a long User-Agent no longer gets past a block ([`9c498eb`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/9c498eb322eb8283ec33c3a5337ca0e372644ff6))
- Middleware: warnings go to the app's logger unless OnWarn takes them ([`e152333`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/e1523338911221dc2a3b304f6364911999645f4d))

## 3.0.9 - 2026-12-23

### Fixes

- Require InternetData 4.5.2: the middleware warns once of a non-public client address, whatever the address, and refuses a bound written as a plain map ([`5ceaa50`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/5ceaa5063efd4aea7304905222863d7c714f940c))

## 3.0.8 - 2026-12-20

### Features

- Require InternetData 4.5.1: a NaN bound is refused when built, and 19 more crawlers are named ([`2c6060d`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/2c6060df01cb18071b7b0cde74e3096deee924b4))

## 3.0.7 - 2026-12-16

### Features

- Require InternetData 4.5.0: IP Place reads as IsPlace and Place, and 18 more crawlers are named ([`253a591`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/253a591335741f68791dc7d7f29d5a5a7b2a3a8a))

## 3.0.6 - 2026-12-11

### Features

- Require InternetData 4.4.0: an IP ranges answer reads the domains it is listed under, and 9 more crawlers are named ([`97faeee`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/97faeee693069a94a66629a04d5704fb7fd5a4c2))

## 3.0.5 - 2026-12-08

### Fixes

- Require InternetData 4.3.1: AllowBots sends the User-Agent of 36 more named crawlers ([`6ddb808`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/6ddb808afd5aac06e8d9c336b0b69277c6c7c9d7))

## 3.0.4 - 2026-12-07

### Features

- Require InternetData 4.3.0: a spent quota's 429 is logged once a minute ([`d08acf7`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/d08acf7af5eb8d7f7fc638f33da3a16c96b2e8c7))

## 3.0.3 - 2026-12-05

### Features

- Require InternetData 4.2.0: ISP proxies read as IsIspproxy and Ispproxy ([`697dc39`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/697dc39387adb3402c28964bfbb7f78fde98e45c))

### Fixes

- Docs: a free key answers the basics on its quota ([`063075a`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/063075a31b29b6b2423c6198957ed5f1bfddbaab))

## 3.0.2 - 2026-12-03

### Features

- Require InternetData 4.1.0: reverse_ip, reverse_asn, reverse_ns, reverse_mx and a domain's company ([`06b3f24`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/06b3f24210d617ccfaed0bc4de02e4c2fd2aa264))

## 3.0.1 - 2026-11-30

### Fixes

- Require InternetData 4.0.1: a database refusal's error is read before its rc ([`2cf1ee9`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/2cf1ee97dbbccf7e5224d9f4ff87cccd656ff82b))

## 3.0.0 - 2026-11-29

### Breaking changes

- Require InternetData 4.0.0: a capped answer raises quota_exceeded, and a member the plan lacks reads null ([`e7e0bb2`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/e7e0bb2558cca68efdcc9283d130276520425688))

### Features

- Log a capped lookup at error level through the app's logger, at most once a minute ([`42f357b`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/42f357bb940da2b82af2f9e379d35168c8c05da9))

## 2.1.4 - 2026-11-29

### Features

- Require InternetData 3.5.0: a lookup answer without the company or the abuse contact reads ([`641bb48`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/641bb483b3806008d34103fd0fcbf7211b8d18f7))

## 2.1.3 - 2026-11-28

### Features

- Require InternetData 3.4.0: AllowBots sends only a crawler's User-Agent, at most four an address ([`e7b855b`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/e7b855b3c506539a5729f45b8cdf6c9fc702d3c1))

## 2.1.2 - 2026-11-27

### Features

- Require InternetData 3.3.0: an answer without the AS's type reads ([`89d8802`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/89d88029a7d577ced5e80673e4b7339e60bc88c6))

## 2.1.1 - 2026-11-26

### Features

- Require InternetData 3.2.0: a keyless answer without the bot, carrier, satellite and service flags reads ([`b4d41f7`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/b4d41f7439918b9c31050f5d6c1d49ebcc829801))

## 2.1.0 - 2026-11-25

### Features

- Require InternetData 3.1.0: a visitor's user agent, and AllowBots in the middleware core ([`c9a1a6d`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/c9a1a6d980a40cf4a210844d84c4312accf31c91))
- AllowBots lets a verified crawler through ([`2e5aa98`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/2e5aa98238284da5290b0ce3d1849ef2ec32c9af))

## 2.0.0 - 2026-11-24

### Breaking changes

- Require InternetData 3.0.0: a vocabulary value the API adds reads, and a list member matches any element ([`8d0badc`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/8d0badc4c6ae7899064fbc99c344cb9876bf4742))

## 1.0.6 - 2026-11-23

### Fixes

- Require InternetData 2.15.2: it says what a bot's provider and provider name hold for an address that is not verified ([`01c9a14`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/01c9a14af806ae1b0950ff1ac2970b4ab20f796a))

## 1.0.5 - 2026-11-23

### Fixes

- Require InternetData 2.15.1: it refuses an answer missing the AS's country or RPKI status ([`e0825ba`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/e0825ba4544ec4c97e65371f04f26577edfe3db9))

## 1.0.4 - 2026-11-22

### Features

- Require InternetData 2.15.0: it reads whether a bot uses an address, and whose ([`c6dc2c9`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/c6dc2c9d45a1b58f486c33cded0c8795214058cc))

## 1.0.3 - 2026-11-20

### Fixes

- Require InternetData 2.14.0: it reads a paid domain answer's new members ([`36b425a`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/36b425a881621c4ffe54363842c072a138ebbda2))

## 1.0.2 - 2026-11-20

### Fixes

- Require InternetData 2.13.0: a reduced answer is cached a minute at most ([`ff10a36`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/ff10a369d1474f3540f87a1d45fd70b373a06d12))

## 1.0.1 - 2026-11-14

### Fixes

- Require InternetData 2.9.1: a 403 can mean the key lacks the ip.lookup scope ([`927a335`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/927a33523aad32f3919e9628454608677997c340))

## 1.0.0 - 2026-11-14

### Features

- Attach the visitor's InternetData record to every request's `HttpContext`, read with `GetInternetData`: the location, the network and the company behind the address, and the anonymity and hosting flags your plan serves ([`2cbcbd5`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/2cbcbd553cef78c6d5436947dae7ec8813bc15fa))
- Refuse a request with a `BlockCondition` written in the shape of a result, by country, network type, anonymity or any other member, with 403 or an `OnBlocked` of your own ([`2cbcbd5`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/2cbcbd553cef78c6d5436947dae7ec8813bc15fa))
- Choose where the client address comes from: the connection's address by default, `IpSelectors.ForwardedFor`, `IpSelectors.Header` for a header your edge writes, or a function of your own ([`2cbcbd5`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/2cbcbd553cef78c6d5436947dae7ec8813bc15fa))
- Fail open on any lookup failure unless `FailClosed` is set, with a 2500 ms bound, no retry and a cache per middleware by default ([`2cbcbd5`](https://github.com/internetdata/sdk-dotnet-aspnetcore/commit/2cbcbd553cef78c6d5436947dae7ec8813bc15fa))
