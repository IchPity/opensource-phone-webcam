#pragma once

#include "../src/Formats.h"

// Computes what Converter has to deliver: slowly, pixel by pixel and with real numbers, so that it is easy to verify.
// The rows of the result have no gaps.
std::vector<BYTE> ConvertSlowly(const Picture& picture, const Format& format);
