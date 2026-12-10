// 라이트/다크 전환. 저장은 localStorage(없으면 시스템 설정 따름). 외부 요청 없음.
(function () {
  var root = document.documentElement;
  var saved = null;
  try { saved = localStorage.getItem("mock-theme"); } catch (e) {}
  var dark = saved ? saved === "dark" : window.matchMedia && matchMedia("(prefers-color-scheme: dark)").matches;
  root.setAttribute("data-theme", dark ? "dark" : "light");
  document.addEventListener("DOMContentLoaded", function () {
    var b = document.getElementById("theme-toggle");
    if (!b) return;
    function label() { b.textContent = root.getAttribute("data-theme") === "dark" ? "라이트로 전환" : "다크로 전환"; }
    label();
    b.addEventListener("click", function () {
      var next = root.getAttribute("data-theme") === "dark" ? "light" : "dark";
      root.setAttribute("data-theme", next);
      try { localStorage.setItem("mock-theme", next); } catch (e) {}
      label();
    });
  });
})();
