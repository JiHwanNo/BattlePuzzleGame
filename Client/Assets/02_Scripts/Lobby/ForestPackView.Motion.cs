using System.Collections;
using UnityEngine;

/// <summary>햇살 한 잎의 카드 배분, 선택한 한 장의 확대, 나머지 네 장의 공개와 결과 모음.</summary>
internal sealed partial class ForestPackView
{
    private static readonly Vector2 Focus = new Vector2(0f, 126f);
    private const float RevealTime = 1.54f;
    private const float ResultsTime = .42f;
    private const float ResultDelay = .075f;

    /// <summary>카드가 멈추는 위치는 프리팹에 배치된 선택 영역의 중심과 일치시킨다.</summary>
    private Vector2 Seat(int index) => ((RectTransform)Picks[index].transform).anchoredPosition;

    /// <summary>중앙 카드 더미에서 순서대로 펼친 뒤 다섯 자리의 선택을 허용한다.</summary>
    private IEnumerator Deal()
    {
        Opening(Pack.Won.Length + 1);
        foreach (ForestPackCard card in Choices)
        {
            card.Back(_back);
            card.Place(Vector2.zero, .4f);
        }
        float elapsed = 0f;
        do
        {
            yield return null;
            elapsed += Time.unscaledDeltaTime;
            for (int i = 0; i < Choices.Length; i++)
            {
                float u = Mathf.Clamp01((elapsed - i * .055f) / .46f);
                float p = 1f - Mathf.Pow(1f - u, 3f);
                RectTransform rect = Choices[i].Rect;
                rect.anchoredPosition = Vector2.Lerp(new Vector2(0, 110), Seat(i), p);
                rect.localScale = Vector3.one * (Mathf.Lerp(.4f, DealScale, p) + .065f * Mathf.Sin(Mathf.PI * u));
            }
        } while (elapsed < .7f);
        foreach (UnityEngine.UI.Button pick in Picks)
        {
            pick.gameObject.SetActive(true);
        }
        Buttons(null, Pack.Total > 1);
    }

    /// <summary>선택한 후보를 가장 앞으로 올린다. 다른 네 장은 선택 자리를 건너뛰고 기존 순서로 정렬한다.</summary>
    private IEnumerator Reveal()
    {
        int chosen = Pack.Choice;
        int count = Pack.Won.Length;
        Opening(count);
        for (int i = 0; i < Choices.Length; i++)
        {
            Choices[i].Back(_back);
            Choices[i].Place(Seat(i), DealScale);
        }
        Choices[chosen].transform.SetAsLastSibling();
        bool titled = false;
        bool cheered = false;
        int flipped = 0;
        float elapsed = 0f;
        do
        {
            yield return null;
            elapsed += Time.unscaledDeltaTime;
            for (int i = 0; i < Choices.Length; i++)
            {
                Turn(i, chosen, elapsed, ref flipped);
            }
            if (!titled && elapsed >= .53f)
            {
                Title.text = LocalizationManager.Text("pack.met");
                titled = true;
            }
            Title.alpha = Mathf.Clamp01(Mathf.Abs(elapsed - .53f) * 4f);
            if (!cheered && elapsed >= .62f)
            {
                Choices[chosen].Portrait.PlaySpecial();
                cheered = true;
            }
            ForestPackEffect.Shine(Sparks, Focus, elapsed - .52f, Pack.Won[count - 1].StarCount >= 3);
        } while (elapsed < RevealTime);
        string next = count == Pack.Total ? "pack.summary" : "pack.next";
        Buttons(Pack.Total == 1 ? "pack.confirm" : next, count < Pack.Total);
        Actions.alpha = 0f;
        while (Actions.alpha < 1f)
        {
            yield return null;
            Actions.alpha = Mathf.Min(1f, Actions.alpha + Time.unscaledDeltaTime / .22f);
        }
    }

    /// <summary>카드가 옆면을 보이는 시점에만 앞면을 바꾼다. 큰 시간 간격에도 한 장당 한 번만 바인딩한다.</summary>
    private void Turn(int index, int chosen, float elapsed, ref int flipped)
    {
        ForestPackCard card = Choices[index];
        bool focus = index == chosen;
        int slot = index < chosen ? index : index - 1;
        float move = Mathf.Clamp01(elapsed / .74f);
        float flip = Mathf.Clamp01((elapsed - .19f) / .46f);
        Vector2 target = Focus;
        float size = 1.85f;
        if (!focus)
        {
            target = new Vector2((slot - 1.5f) * 162f, -291f);
            move = Mathf.Clamp01((elapsed - .11f - .035f * slot) / .67f);
            flip = Mathf.Clamp01((elapsed - .85f - .07f * slot) / .29f);
            size = .69f;
        }
        float blend = Mathf.SmoothStep(0f, 1f, move);
        Vector2 center = Vector2.Lerp(Seat(index), target, blend);
        float scale = Mathf.Lerp(DealScale, size, blend);
        float angle = 0f;
        if (focus)
        {
            scale += .16f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((elapsed - .5f) / .54f));
            center.y += 47f * Mathf.Sin(Mathf.PI * blend);
            angle = 7f * Mathf.Sin(Mathf.PI * blend);
        }
        else
        {
            card.Visibility.alpha = 1f - .19f * blend;
        }
        float yaw = 180f * Mathf.SmoothStep(0f, 1f, flip);
        if (flip >= .5f)
        {
            yaw -= 180f;
            if ((flipped & (1 << index)) == 0)
            {
                card.Show(Pack.Revealed[index], _field, _front);
                flipped |= 1 << index;
            }
        }
        card.Rect.anchoredPosition = center;
        card.Rect.localRotation = Quaternion.Euler(0f, yaw, angle);
        card.Rect.localScale = Vector3.one * scale;
    }

    /// <summary>자동으로 뽑은 팩만 빠르게 넘긴다. 금별 카드는 별도 강조 전까지 가린다.</summary>
    private IEnumerator AutoOpen(int before)
    {
        Page("", LocalizationManager.Text("pack.opening"));
        Feature.Back(_back);
        Feature.Place(Vector2.zero, 1.4f);
        for (int i = before; i < Pack.Total; i++)
        {
            Heading.text = LocalizationManager.Text("pack.count", i + 1, Pack.Total);
            float time = 0f;
            while (time < 1f)
            {
                time = Mathf.Min(1f, time + Time.unscaledDeltaTime / .14f);
                Feature.Rect.anchoredPosition = Vector2.up * Mathf.Lerp(-90f, 275f, time);
                Feature.Rect.localScale = Vector3.one * Mathf.Lerp(1.4f, .7f, time);
                Feature.Visibility.alpha = 1f - time * time;
                yield return null;
            }
        }
    }

    /// <summary>자동 개봉에서도 4성 획득 순서를 지키고 다음 버튼 입력을 기다린다.</summary>
    private IEnumerator Spotlight(LobbyCard card, string next)
    {
        Page(LocalizationManager.Text("pack.rare"), LocalizationManager.Text("pack.four"));
        Feature.Place(new Vector2(0, 46), .65f);
        Feature.Show(card, _field, _front);
        Feature.Portrait.PlaySpecial();
        float time = 0f;
        do
        {
            yield return null;
            time += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(time / 1.15f);
            float scale = Mathf.SmoothStep(.65f, 2.27f, u * 1.7f) + Mathf.Sin(u * Mathf.PI) * .17f;
            Feature.Rect.localScale = Vector3.one * scale;
            ForestPackEffect.Shine(Sparks, Feature.Rect.anchoredPosition, time, true);
        } while (time < 1.15f);
        Buttons(next, false);
        _awaiting = true;
        Controls.interactable = true;
        while (_awaiting)
        {
            yield return null;
        }
        Controls.interactable = false;
    }

    /// <summary>다섯 장은 3·2, 열 장은 4·4·2로 획득 순서대로 공개한다.</summary>
    private IEnumerator Results()
    {
        Page(LocalizationManager.Text("pack.result"), LocalizationManager.Text("pack.total", Pack.Total));
        _summary = true;
        bool five = Pack.Total == 5;
        int columns = five ? 3 : 4;
        for (int i = 0; i < Pack.Total; i++)
        {
            int row = i / columns;
            int width = Mathf.Min(columns, Pack.Total - row * columns);
            Vector2 center = new Vector2((i % columns - (width - 1) * .5f) * (five ? 229 : 187),
                (five ? 197 : 284) - row * (five ? 320 : 256));
            Rewards[i].Place(center, 0f);
            Rewards[i].Show(Pack.Won[i], _field, _front);
        }
        float elapsed = 0f;
        do
        {
            yield return null;
            elapsed += Time.unscaledDeltaTime;
            for (int i = 0; i < Pack.Total; i++)
            {
                float u = Mathf.Clamp01((elapsed - i * ResultDelay) / ResultsTime);
                Rewards[i].Rect.localScale = Vector3.one * (five ? 1.05f : .86f) * (u + .29f * Mathf.Sin(Mathf.PI * u));
            }
        } while (elapsed < ResultsTime + Pack.Total * ResultDelay);
        Buttons("pack.confirm", false);
    }
}
