#pragma once

#include "PipeServer.h"

// Shows a new picture again and again while this object exists. Its brightness tells it apart from those before.
class Movie
{
public:
    // Called for the time to the next picture in milliseconds
    using NextInterval = std::function<double()>;

    Movie(FakeApp& app, NextInterval nextInterval);

    // When the picture with this brightness was shown last. The placeholder is darker than all of them.
    double TimeOf(BYTE brightness) const;
    static constexpr BYTE Darkest = 60;

private:
    void Play(FakeApp& app, const NextInterval& nextInterval, std::stop_token stop);

    std::vector<std::shared_ptr<const Picture>> m_pictures;
    mutable std::mutex m_lock;
    std::map<BYTE, double> m_shown;
    std::jthread m_thread;
};
