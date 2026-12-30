// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections.Frozen;
using System.Globalization;

namespace PuddleJumper.Core;

/// <summary>Connections from one country that have ended.</summary>
/// <param name="Code">Two upper-case letters, or <see cref="CountryNames.Unknown"/>.</param>
public readonly record struct CountryCount(string Code, long Connections);

/// <summary>
/// Names for the two-letter codes in the lists the proxy ships (assets\geoip, from Tor): ISO 3166-1, and the few extra codes the lists use.
/// A code with no name is shown as its two letters, never hidden.
/// </summary>
public static class CountryNames
{
    /// <summary>The proxy's own word when the lists are not there, or the address is in none of their ranges.</summary>
    public const string Unknown = "??";

    public const string UnknownText = "places that are not known";

    private const string Table =
        "AD=Andorra;AE=the United Arab Emirates;AF=Afghanistan;AG=Antigua and Barbuda;AI=Anguilla;AL=Albania;AM=Armenia;AO=Angola;AQ=Antarctica;AR=Argentina;AS=American Samoa;AT=Austria;AU=Australia;AW=Aruba;AX=the Aland Islands;AZ=Azerbaijan;" +
        "BA=Bosnia and Herzegovina;BB=Barbados;BD=Bangladesh;BE=Belgium;BF=Burkina Faso;BG=Bulgaria;BH=Bahrain;BI=Burundi;BJ=Benin;BL=Saint Barthelemy;BM=Bermuda;BN=Brunei;BO=Bolivia;BQ=Bonaire, Sint Eustatius and Saba;BR=Brazil;BS=the Bahamas;BT=Bhutan;BV=Bouvet Island;BW=Botswana;BY=Belarus;BZ=Belize;" +
        "CA=Canada;CC=the Cocos Islands;CD=the Democratic Republic of the Congo;CF=the Central African Republic;CG=the Republic of the Congo;CH=Switzerland;CI=Cote d'Ivoire;CK=the Cook Islands;CL=Chile;CM=Cameroon;CN=China;CO=Colombia;CR=Costa Rica;CU=Cuba;CV=Cape Verde;CW=Curacao;CX=Christmas Island;CY=Cyprus;CZ=Czechia;" +
        "DE=Germany;DJ=Djibouti;DK=Denmark;DM=Dominica;DO=the Dominican Republic;DZ=Algeria;EC=Ecuador;EE=Estonia;EG=Egypt;EH=Western Sahara;ER=Eritrea;ES=Spain;ET=Ethiopia;FI=Finland;FJ=Fiji;FK=the Falkland Islands;FM=Micronesia;FO=the Faroe Islands;FR=France;" +
        "GA=Gabon;GB=the United Kingdom;GD=Grenada;GE=Georgia;GF=French Guiana;GG=Guernsey;GH=Ghana;GI=Gibraltar;GL=Greenland;GM=the Gambia;GN=Guinea;GP=Guadeloupe;GQ=Equatorial Guinea;GR=Greece;GS=South Georgia and the South Sandwich Islands;GT=Guatemala;GU=Guam;GW=Guinea-Bissau;GY=Guyana;" +
        "HK=Hong Kong;HM=Heard Island and McDonald Islands;HN=Honduras;HR=Croatia;HT=Haiti;HU=Hungary;ID=Indonesia;IE=Ireland;IL=Israel;IM=the Isle of Man;IN=India;IO=the British Indian Ocean Territory;IQ=Iraq;IR=Iran;IS=Iceland;IT=Italy;JE=Jersey;JM=Jamaica;JO=Jordan;JP=Japan;" +
        "KE=Kenya;KG=Kyrgyzstan;KH=Cambodia;KI=Kiribati;KM=the Comoros;KN=Saint Kitts and Nevis;KP=North Korea;KR=South Korea;KW=Kuwait;KY=the Cayman Islands;KZ=Kazakhstan;LA=Laos;LB=Lebanon;LC=Saint Lucia;LI=Liechtenstein;LK=Sri Lanka;LR=Liberia;LS=Lesotho;LT=Lithuania;LU=Luxembourg;LV=Latvia;LY=Libya;" +
        "MA=Morocco;MC=Monaco;MD=Moldova;ME=Montenegro;MF=Saint Martin;MG=Madagascar;MH=the Marshall Islands;MK=North Macedonia;ML=Mali;MM=Myanmar;MN=Mongolia;MO=Macao;MP=the Northern Mariana Islands;MQ=Martinique;MR=Mauritania;MS=Montserrat;MT=Malta;MU=Mauritius;MV=the Maldives;MW=Malawi;MX=Mexico;MY=Malaysia;MZ=Mozambique;" +
        "NA=Namibia;NC=New Caledonia;NE=Niger;NF=Norfolk Island;NG=Nigeria;NI=Nicaragua;NL=the Netherlands;NO=Norway;NP=Nepal;NR=Nauru;NU=Niue;NZ=New Zealand;OM=Oman;PA=Panama;PE=Peru;PF=French Polynesia;PG=Papua New Guinea;PH=the Philippines;PK=Pakistan;PL=Poland;PM=Saint Pierre and Miquelon;PN=the Pitcairn Islands;PR=Puerto Rico;PS=Palestine;PT=Portugal;PW=Palau;PY=Paraguay;" +
        "QA=Qatar;RE=Reunion;RO=Romania;RS=Serbia;RU=Russia;RW=Rwanda;SA=Saudi Arabia;SB=the Solomon Islands;SC=Seychelles;SD=Sudan;SE=Sweden;SG=Singapore;SH=Saint Helena;SI=Slovenia;SJ=Svalbard and Jan Mayen;SK=Slovakia;SL=Sierra Leone;SM=San Marino;SN=Senegal;SO=Somalia;SR=Suriname;SS=South Sudan;ST=Sao Tome and Principe;SV=El Salvador;SX=Sint Maarten;SY=Syria;SZ=Eswatini;" +
        "TC=the Turks and Caicos Islands;TD=Chad;TF=the French Southern Territories;TG=Togo;TH=Thailand;TJ=Tajikistan;TK=Tokelau;TL=Timor-Leste;TM=Turkmenistan;TN=Tunisia;TO=Tonga;TR=Turkey;TT=Trinidad and Tobago;TV=Tuvalu;TW=Taiwan;TZ=Tanzania;" +
        "UA=Ukraine;UG=Uganda;UM=the United States Minor Outlying Islands;US=the United States;UY=Uruguay;UZ=Uzbekistan;VA=the Vatican City;VC=Saint Vincent and the Grenadines;VE=Venezuela;VG=the British Virgin Islands;VI=the US Virgin Islands;VN=Vietnam;VU=Vanuatu;WF=Wallis and Futuna;WS=Samoa;YE=Yemen;YT=Mayotte;ZA=South Africa;ZM=Zambia;ZW=Zimbabwe;" +
        // codes the shipped lists use that are not (or no longer) ISO 3166-1 countries
        "AN=the Netherlands Antilles;AP=the Asia-Pacific region;CS=Serbia and Montenegro;EU=Europe;UK=the United Kingdom";

    private static readonly FrozenDictionary<string, string> Names = Table.Split(';').Select(p => p.Split('=')).ToFrozenDictionary(p => p[0], p => p[1], StringComparer.Ordinal);

    /// <summary>The most countries the sentence names.</summary>
    public const int MaxNamed = 3;

    public static IReadOnlyCollection<string> Codes => Names.Keys;

    /// <summary>With "the" where English says it, or the code itself when there is no name.</summary>
    public static string Name(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (code == Unknown) { return UnknownText; }
        return Names.TryGetValue(code, out string? name) ? name : code;
    }

    /// <summary>
    /// Where connections came from, in one sentence; empty when none have ended. The counts are connections, not people. The sharing
    /// program keeps them in memory (a restart of the PC or an update ends them, a stop does not), so the sentence names no time but
    /// "recent". Unknown countries are always stated separately. The biggest are named only when all are, or when more than half of
    /// all connections came from them.
    /// </summary>
    public static string Sentence(IReadOnlyList<CountryCount> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        List<CountryCount> some = [.. counts.Where(c => c.Connections > 0)];
        // by name, not by code: the lists have two codes for the United Kingdom
        List<(string Name, double Connections)> known = [.. some.Where(c => c.Code != Unknown)
            .GroupBy(c => Name(c.Code), StringComparer.Ordinal)
            .Select(g => (Name: g.Key, Connections: g.Sum(c => (double)c.Connections)))
            .OrderByDescending(c => c.Connections)
            .ThenBy(c => c.Name, StringComparer.Ordinal)];
        bool unknown = some.Any(c => c.Code == Unknown);
        if (known.Count == 0 && !unknown) { return string.Empty; }
        const string Since = "Recent connections came from ";
        if (known.Count == 0) { return "The countries people connected from are not known."; }
        List<string> top = [.. known.Take(MaxNamed).Select(c => c.Name)];
        bool most = known.Take(MaxNamed).Sum(c => c.Connections) * 2 > some.Sum(c => (double)c.Connections);
        string where = known.Count switch
        {
            1 => "1 country: " + top[0] + ".",
            _ when known.Count <= MaxNamed => string.Create(CultureInfo.CurrentCulture, $"{known.Count} countries: {Join(top)}."),
            _ when most => string.Create(CultureInfo.CurrentCulture, $"{known.Count} countries, most from {Join(top)}."),
            _ => string.Create(CultureInfo.CurrentCulture, $"{known.Count} countries."),
        };
        return Since + where + (unknown ? " Some came from " + UnknownText + "." : string.Empty);
    }

    private static string Join(List<string> names) => names.Count switch
    {
        1 => names[0],
        2 => names[0] + " and " + names[1],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };
}
