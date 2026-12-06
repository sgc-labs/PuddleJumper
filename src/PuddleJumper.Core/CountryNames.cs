// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections.Frozen;
using System.Globalization;

namespace PuddleJumper.Core;

/// <summary>Connections from one country, as the proxy counts them (issue #30).</summary>
/// <param name="Code">The country's two-letter code as the proxy's list gives it (upper case), or <see cref="CountryNames.Unknown"/>.</param>
/// <param name="Connections">Connections that have ended, from there.</param>
public readonly record struct CountryCount(string Code, long Connections);

/// <summary>
/// Country names for the two-letter codes in the lists the proxy ships (assets\geoip, from Tor), and the one plain sentence the main window shows
/// about them. The table is written out here (no new dependency): the ISO 3166-1 codes in English, and the few extra codes the lists use.
/// A code with no name is shown as its two letters, never hidden.
/// </summary>
public static class CountryNames
{
    /// <summary>What the proxy's counter says when the country is not known: the lists were not there, or the address is in none of their ranges.</summary>
    public const string Unknown = "??";

    /// <summary>What the person reads for <see cref="Unknown"/>.</summary>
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
    public const int MostNamed = 3;

    /// <summary>Every code that has a name.</summary>
    public static IReadOnlyCollection<string> Codes => Names.Keys;

    /// <summary>The name for a code (with "the" where English says it), or the code itself when there is no name; <see cref="UnknownText"/> for <see cref="Unknown"/>.</summary>
    public static string Name(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (code == Unknown) { return UnknownText; }
        return Names.TryGetValue(code, out string? name) ? name : code;
    }

    /// <summary>
    /// The one plain sentence about where connections have come from, or empty when there is nothing to say (none have finished since the proxy started).
    /// The counts are connections that have ended, not people, and they start again from zero each time the proxy starts up (its counter is in memory),
    /// so the sentence says "since the proxy last started up". Countries are counted without the unknown ones, which are said separately and never hidden.
    /// </summary>
    /// <param name="counts">What the proxy's page says, one entry per country.</param>
    public static string Sentence(IReadOnlyList<CountryCount> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        List<CountryCount> known = [.. counts.Where(c => c.Code != Unknown && c.Connections > 0)];
        bool unknown = counts.Any(c => c.Code == Unknown && c.Connections > 0);
        if (known.Count == 0 && !unknown) { return string.Empty; }
        const string Since = "Since Puddle Jumper last started up, connections have come from ";
        if (known.Count == 0) { return "Since Puddle Jumper last started up, connections have come in, but where they came from is not known."; }
        List<string> top = [.. known.OrderByDescending(c => c.Connections).ThenBy(c => Name(c.Code), StringComparer.Ordinal).Take(MostNamed).Select(c => Name(c.Code))];
        string where = known.Count switch
        {
            1 => "1 country: " + top[0] + ".",
            _ when known.Count <= MostNamed => string.Create(CultureInfo.CurrentCulture, $"{known.Count} countries: {Join(top)}."),
            _ => string.Create(CultureInfo.CurrentCulture, $"{known.Count} countries, most from {Join(top)}."),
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
