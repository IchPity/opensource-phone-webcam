#include "pch.h"
#include "Movie.h"
#include "Pictures.h"
#include "Test.h"

Movie::Movie(FakeApp& app, NextInterval nextInterval)
{
    for (BYTE brightness = Darkest; brightness < 230; ++brightness)
    {
        m_pictures.push_back(PlainPicture(640, 360, brightness));
    }
    m_thread = std::jthread([this, &app, nextInterval = std::move(nextInterval)](std::stop_token stop) {
        Play(app, nextInterval, stop);
    });
}

double Movie::TimeOf(BYTE brightness) const
{
    const std::scoped_lock lock(m_lock);
    const auto place = m_shown.find(brightness);
    CHECK(place != m_shown.end());
    return place->second;
}

void Movie::Play(FakeApp& app, const NextInterval& nextInterval, std::stop_token stop)
{
    double next = Now();
    for (size_t i = 0; !stop.stop_requested(); ++i)
    {
        const auto& picture = m_pictures[i % m_pictures.size()];
        {
            const std::scoped_lock lock(m_lock);
            m_shown[picture->pixels[0]] = Now();
        }
        app.Show(picture);
        next += nextInterval();
        SleepUntil(next);
    }
}
