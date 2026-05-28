Hole Table - CATIA V5 (2020+)
=============================

Gereksinimler
-------------
- CATIA V5 R28 veya üzeri (2020+) açık ve çalışır durumda
- Windows, .NET Framework 4.7.2
- Proje Platform Target: x86 (CATIA 32-bit COM ile uyumlu)

Derleme
-------
Visual Studio ile Hole_Table.sln açın, Release | x86 derleyin.
Çıktı: bin\Release\Hole_Table.exe

Kullanım
--------
1. CATIA'da .CATDrawing açın (generatif görünüm + bağlı .CATPart).
2. Hole_Table.exe çalıştırın.
3. X Axis / Y Axis seçin (tablodaki X sütunu ölçüm ekseni).
4. New Table:
   - Çizim görünümünü seçin
   - X mesafesi için referans kenar
   - Z mesafesi için referans kenar
5. Update Table:
   - Aynı çizimde önce oluşturulmuş tablo gerekir
   - Delikler feature yolu + konum + tip ile eşlenir
   - Silinen delikler: numara kalır, hücreler "-"
   - Yeni delikler tablonun altına eklenir
   - Delik numarası delik kimliğine (GUID) bağlıdır; konum değişince numara delikle birlikte gider

Tablo
-----
- Başlık: {GÖRÜNÜM ADI} HOLE TABLE
- Sütunlar: NO | X | Z | DIAMETER | DEPTH | THREAD | TYPE
- Aynı tip delikler gruplanır; TYPE sütunu dikey birleştirilir
- Sayfa sol alt köşesine yerleştirilir
- Delik numaraları görünümde delik sağ üstünde normal text olarak yazılır

Not
---
CATIA API sürüme göre küçük farklar gösterebilir. GenerativeLinks ve
DrawingTables erişimi için görünümün parçaya linkli olması gerekir.
