#pragma once

// The few vector operations of the converter, for both processors Windows 11 runs on. It needs at least SSE4.1 on x64.

#if defined(_M_ARM64) || defined(_M_ARM64EC)

#include <arm64_neon.h>

using Words = int16x8_t; // Eight numbers with 16 bits
using Sums = int32x4_t;  // Four numbers with 32 bits

struct WordPairs
{
    Words first;
    Words second;
};

inline Words Repeat(short value)
{
    return vdupq_n_s16(value);
}

inline Words Load(const short* words)
{
    return vld1q_s16(words);
}

// Eight bytes
inline Words LoadBytes(const BYTE* bytes)
{
    return vreinterpretq_s16_u16(vmovl_u8(vld1_u8(bytes)));
}

// Eight pairs of bytes, taken apart
inline WordPairs LoadPairs(const BYTE* bytes)
{
    const uint8x8x2_t pairs = vld2_u8(bytes);
    return { vreinterpretq_s16_u16(vmovl_u8(pairs.val[0])), vreinterpretq_s16_u16(vmovl_u8(pairs.val[1])) };
}

// Eight of sixteen bytes. The places are pairs with the number of the byte and 0x80 for the upper half of the word
inline Words PickBytes(const BYTE* bytes, const BYTE* places)
{
    return vreinterpretq_s16_u8(vqtbl1q_u8(vld1q_u8(bytes), vld1q_u8(places)));
}

// Sixteen bytes. Values outside of 0 to 255 become 0 or 255
inline void StoreBytes(BYTE* bytes, Words low, Words high)
{
    vst1q_u8(bytes, vcombine_u8(vqmovun_s16(low), vqmovun_s16(high)));
}

inline void StorePairs(BYTE* bytes, WordPairs pairs)
{
    const uint8x8x2_t packed{ vqmovun_s16(pairs.first), vqmovun_s16(pairs.second) };
    vst2_u8(bytes, packed);
}

// Turns sixteen bytes each of a and b into a, b, a, b ...
inline void StoreInterleaved(BYTE* bytes, const BYTE* a, const BYTE* b)
{
    const uint8x16x2_t pairs{ vld1q_u8(a), vld1q_u8(b) };
    vst2q_u8(bytes, pairs);
}

inline Words Add(Words a, Words b)
{
    return vaddq_s16(a, b);
}

inline Words Subtract(Words a, Words b)
{
    return vsubq_s16(a, b);
}

template <int Bits>
Words ShiftLeft(Words value)
{
    return vshlq_n_s16(value, Bits);
}

template <int Bits>
Words ShiftRight(Words value)
{
    return vshrq_n_s16(value, Bits);
}

// a * b / 32768, rounded
inline Words MultiplyRounded(Words a, Words b)
{
    return vqrdmulhq_s16(a, b);
}

// Repeats each of the first or last four numbers twice
inline Words DoubleLow(Words value)
{
    return vzip1q_s16(value, value);
}

inline Words DoubleHigh(Words value)
{
    return vzip2q_s16(value, value);
}

inline Sums NoSums()
{
    return vdupq_n_s32(0);
}

// Adds the products of a and b, in groups of two
inline Sums AddProducts(Sums sums, Words a, Words b)
{
    const Sums low = vmull_s16(vget_low_s16(a), vget_low_s16(b));
    const Sums high = vmull_high_s16(a, b);
    return vaddq_s32(sums, vpaddq_s32(low, high));
}

// Stores four bytes: the sums / 16384, rounded
inline void StoreTotals(BYTE* bytes, Sums sums)
{
    const int16x4_t words = vrshrn_n_s32(sums, 14);
    vst1_lane_u32(reinterpret_cast<uint32_t*>(bytes), vreinterpret_u32_u8(vqmovun_s16(vcombine_s16(words, words))), 0);
}

#else

#include <smmintrin.h>

using Words = __m128i; // Eight numbers with 16 bits
using Sums = __m128i;  // Four numbers with 32 bits

struct WordPairs
{
    Words first;
    Words second;
};

inline Words Repeat(short value)
{
    return _mm_set1_epi16(value);
}

inline Words Load(const short* words)
{
    return _mm_loadu_si128(reinterpret_cast<const __m128i*>(words));
}

inline Words LoadBytes(const BYTE* bytes)
{
    return _mm_cvtepu8_epi16(_mm_loadl_epi64(reinterpret_cast<const __m128i*>(bytes)));
}

inline WordPairs LoadPairs(const BYTE* bytes)
{
    const __m128i pairs = _mm_loadu_si128(reinterpret_cast<const __m128i*>(bytes));
    return { _mm_and_si128(pairs, _mm_set1_epi16(0xFF)), _mm_srli_epi16(pairs, 8) };
}

inline Words PickBytes(const BYTE* bytes, const BYTE* places)
{
    return _mm_shuffle_epi8(_mm_loadu_si128(reinterpret_cast<const __m128i*>(bytes)),
        _mm_loadu_si128(reinterpret_cast<const __m128i*>(places)));
}

inline void StoreBytes(BYTE* bytes, Words low, Words high)
{
    _mm_storeu_si128(reinterpret_cast<__m128i*>(bytes), _mm_packus_epi16(low, high));
}

inline void StorePairs(BYTE* bytes, WordPairs pairs)
{
    const __m128i packed = _mm_packus_epi16(pairs.first, pairs.second);
    _mm_storeu_si128(reinterpret_cast<__m128i*>(bytes), _mm_unpacklo_epi8(packed, _mm_srli_si128(packed, 8)));
}

inline void StoreInterleaved(BYTE* bytes, const BYTE* a, const BYTE* b)
{
    const __m128i first = _mm_loadu_si128(reinterpret_cast<const __m128i*>(a));
    const __m128i second = _mm_loadu_si128(reinterpret_cast<const __m128i*>(b));
    _mm_storeu_si128(reinterpret_cast<__m128i*>(bytes), _mm_unpacklo_epi8(first, second));
    _mm_storeu_si128(reinterpret_cast<__m128i*>(bytes + 16), _mm_unpackhi_epi8(first, second));
}

inline Words Add(Words a, Words b)
{
    return _mm_add_epi16(a, b);
}

inline Words Subtract(Words a, Words b)
{
    return _mm_sub_epi16(a, b);
}

template <int Bits>
Words ShiftLeft(Words value)
{
    return _mm_slli_epi16(value, Bits);
}

template <int Bits>
Words ShiftRight(Words value)
{
    return _mm_srai_epi16(value, Bits);
}

inline Words MultiplyRounded(Words a, Words b)
{
    return _mm_mulhrs_epi16(a, b);
}

inline Words DoubleLow(Words value)
{
    return _mm_unpacklo_epi16(value, value);
}

inline Words DoubleHigh(Words value)
{
    return _mm_unpackhi_epi16(value, value);
}

inline Sums NoSums()
{
    return _mm_setzero_si128();
}

inline Sums AddProducts(Sums sums, Words a, Words b)
{
    return _mm_add_epi32(sums, _mm_madd_epi16(a, b));
}

inline void StoreTotals(BYTE* bytes, Sums sums)
{
    const Sums rounded = _mm_srai_epi32(_mm_add_epi32(sums, _mm_set1_epi32(1 << 13)), 14);
    const __m128i words = _mm_packs_epi32(rounded, rounded);
    _mm_storeu_si32(bytes, _mm_packus_epi16(words, words));
}

#endif
