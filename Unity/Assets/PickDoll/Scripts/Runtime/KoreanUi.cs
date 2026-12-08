using UnityEngine;

namespace PickDoll
{
    public static class KoreanUi
    {
        public const string Grab = "집기!";
        public const string MoveToAim = "먼저 조준";
        public const string Busy = "뽑는 중…";
        public const string Undiscovered = "미발견";

        static Font typeface;
        // Static 400-weight Noto Sans KR, subsetted to Latin, Korean and UI punctuation. See PickDollKorean-OFL.txt.
        public static Font Typeface => typeface ? typeface : typeface = Resources.Load<Font>("PickDollKorean");

        // Presentation only. The authored names, species keys and receipt formats remain stable.
        public static string PrizeName(string species, string fallback) => species switch
        {
            "bear" => "민트 곰",
            "rabbit" => "베리 토끼",
            "penguin" => "써니 펭귄",
            "hoodie_otter" => "코코아 후드 수달",
            "carrot_bunny" => "당근 토끼",
            "cream_cushion" => "구름 쿠션",
            "patch_cat" => "반짝 고양이",
            "mandarin_octopus" => "귤빛 문어",
            "blueberry_whale" => "블루베리 고래",
            "cherry_mushroom" => "체리 버섯",
            "mocha_hedgehog" => "모카 고슴도치",
            "pistachio_turtle" => "피스타치오 거북",
            _ => fallback
        };
    }
}
