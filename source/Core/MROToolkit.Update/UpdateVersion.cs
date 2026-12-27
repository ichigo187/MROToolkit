using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace MROToolkit.Update;

internal static class UpdateVersion
{
	private static readonly Regex DottedCore = new Regex(
		"^[vV]?(?<core>[0-9]+(?:\\.[0-9]+)*)(?<suffix>.*)$",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	internal static IReadOnlyList<int> NumberSegments(string? version)
	{
		List<int> list = new List<int>();
		if (string.IsNullOrWhiteSpace(version))
		{
			return list;
		}
		StringBuilder stringBuilder = new StringBuilder();
		foreach (char c in version)
		{
			if (char.IsAsciiDigit(c))
			{
				stringBuilder.Append(c);
			}
			else if (stringBuilder.Length != 0)
			{
				list.Add(ParseSegment(stringBuilder.ToString()));
				stringBuilder.Clear();
			}
		}
		if (stringBuilder.Length > 0)
		{
			list.Add(ParseSegment(stringBuilder.ToString()));
		}
		return list;
	}

	private static int ParseSegment(string digits)
	{
		if (!int.TryParse(digits, out var result))
		{
			return int.MaxValue;
		}
		return result;
	}

	internal static int Compare(string? left, string? right)
	{
		VersionParts leftParts = Parse(left);
		VersionParts rightParts = Parse(right);

		int coreResult = CompareSegments(leftParts.Core, rightParts.Core);
		if (coreResult != 0)
		{
			return coreResult;
		}

		bool leftHasPrerelease = leftParts.Prerelease.Count > 0;
		bool rightHasPrerelease = rightParts.Prerelease.Count > 0;
		if (!leftHasPrerelease && !rightHasPrerelease)
		{
			return 0;
		}
		// 同版本号下，正式版高于任何 alpha/beta 等预发布版本。
		if (!leftHasPrerelease)
		{
			return 1;
		}
		if (!rightHasPrerelease)
		{
			return -1;
		}
		return ComparePrerelease(leftParts.Prerelease, rightParts.Prerelease);
	}

	internal static bool IsNewer(string? candidate, string? current)
	{
		return Compare(candidate, current) > 0;
	}

	private readonly record struct VersionParts(
		IReadOnlyList<int> Core,
		IReadOnlyList<string> Prerelease);

	private static VersionParts Parse(string? version)
	{
		string text = (version ?? string.Empty).Trim();
		Match match = DottedCore.Match(text);
		if (!match.Success)
		{
			return new VersionParts(NumberSegments(text), Array.Empty<string>());
		}

		string coreText = match.Groups["core"].Value;
		string[] coreParts = coreText.Split('.');
		List<int> core = new List<int>(coreParts.Length);
		foreach (string part in coreParts)
		{
			core.Add(ParseSegment(part));
		}

		string suffix = match.Groups["suffix"].Value;
		int buildIndex = suffix.IndexOf('+');
		if (buildIndex >= 0)
		{
			suffix = suffix.Substring(0, buildIndex);
		}
		suffix = suffix.TrimStart('-', '.', '_');
		return new VersionParts(core, suffix.Length == 0
			? Array.Empty<string>()
			: TokenizePrerelease(suffix));
	}

	private static int CompareSegments(IReadOnlyList<int> left, IReadOnlyList<int> right)
	{
		int common = Math.Min(left.Count, right.Count);
		for (int i = 0; i < common; i++)
		{
			int result = left[i].CompareTo(right[i]);
			if (result != 0)
			{
				return result;
			}
		}
		IReadOnlyList<int> longer = left.Count > right.Count ? left : right;
		for (int i = common; i < longer.Count; i++)
		{
			if (longer[i] != 0)
			{
				return left.Count > right.Count ? 1 : -1;
			}
		}
		return 0;
	}

	private static IReadOnlyList<string> TokenizePrerelease(string text)
	{
		List<string> tokens = new List<string>();
		StringBuilder token = new StringBuilder();
		bool tokenIsDigits = false;
		foreach (char c in text)
		{
			if (c == '.' || c == '-' || c == '_')
			{
				FlushToken(tokens, token);
				tokenIsDigits = false;
				continue;
			}
			bool isDigits = char.IsAsciiDigit(c);
			if (token.Length > 0 && isDigits != tokenIsDigits)
			{
				FlushToken(tokens, token);
			}
			token.Append(c);
			tokenIsDigits = isDigits;
		}
		FlushToken(tokens, token);
		return tokens;
	}

	private static void FlushToken(List<string> tokens, StringBuilder token)
	{
		if (token.Length == 0)
		{
			return;
		}
		tokens.Add(token.ToString());
		token.Clear();
	}

	private static int ComparePrerelease(IReadOnlyList<string> left, IReadOnlyList<string> right)
	{
		int common = Math.Min(left.Count, right.Count);
		for (int i = 0; i < common; i++)
		{
			bool leftNumeric = long.TryParse(left[i], out long leftNumber);
			bool rightNumeric = long.TryParse(right[i], out long rightNumber);
			int result;
			if (leftNumeric && rightNumeric)
			{
				result = leftNumber.CompareTo(rightNumber);
			}
			else if (leftNumeric != rightNumeric)
			{
				result = leftNumeric ? -1 : 1;
			}
			else
			{
				result = StringComparer.OrdinalIgnoreCase.Compare(left[i], right[i]);
			}
			if (result != 0)
			{
				return result;
			}
		}
		return left.Count.CompareTo(right.Count);
	}
}
