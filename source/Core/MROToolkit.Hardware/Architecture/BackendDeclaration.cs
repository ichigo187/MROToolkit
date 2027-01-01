using System.Collections.Generic;

namespace MROToolkit.Hardware.Architecture;

/// <summary>键盘灯亮度范围声明（由实际控制后端提供）。</summary>
internal sealed record KeyboardLightingDeclaration(
	int BrightnessMax,
	bool BrightnessZeroIsOff);

/// <summary>单个功能的声明结果。</summary>
internal sealed record FeatureDeclaration(
	FeatureAvailability State,
	BackendChannel Channel,
	string Reason,
	string[] Sources,
	KeyboardLightingDeclaration? KeyboardLighting = null);

/// <summary>一个后端对功能集合的声明。</summary>
internal sealed record BackendFeatureDeclaration(
	BackendKind Kind,
	IReadOnlyDictionary<FeatureId, FeatureDeclaration> Features);
