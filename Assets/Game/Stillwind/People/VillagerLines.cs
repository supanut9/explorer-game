namespace Stillwind
{
    /// <summary>What the villagers say. A line has at most 84 characters. Stories are told from top to bottom, two in a visit, each once
    /// in a journey, so they may build on each other and on what the neighbours tell.</summary>
    public sealed partial class VillagerBook
    {
        // Wren: patient, notices everything. A mother nobody believed about the whale, and a lost hat.
        static Line[] Wren() => new[]
        {
            News(Fact.Mill, "The mill creaks again. My father put that in. On purpose, he always said.", "nod", Mention.Mill),
            News(Fact.Stones, "I knew those stones when they were pebbles. They've kept their voices.", "nod", Mention.Stones),
            News(Fact.Gate, "A river again. We'll have to take the washing off the riverbed.", "laugh"),
            News(Fact.Tree, "The old tree is shining again, I hear. My sister would've climbed it.", "point", Mention.Tree),
            News(Fact.Lamp, "That light used to tell me when to put the kettle on. It's on now.", "point", Mention.Lamp),
            News(Fact.Bell, "The bell. My mother told me to listen for it. I'd nearly stopped.", "nod", Mention.Bell),
            News(Fact.AllSix, "That's all six. My mother said to look up when it happened. I'm looking.", "point", Mention.Whale),
            News(Fact.Whale, "There she is. I left out the part about the size of her.", "point", Mention.Whale),
            News(Fact.Called, "You wave at the sky and a whale comes. I wave at Tam and get a nod.", "wave"),
            News(Fact.Ridden, "You stood on her back. My mother would ask if it was soft. So. Was it?", "clap", Mention.Whale),

            Moment(Fact.Apple, "An apple. My teeth and I thank you separately.", "bow"),
            Moment(Fact.Bread, "Bram's bread, and still warm. You must have run.", "clap"),
            Moment(Fact.Coconut, "A coconut. I don't have the tools for that. Or the arms.", "shrug"),
            Moment(Fact.Stone, "That's a good flat one. Throw it low. My sister got nine out of one like that.", "throw"),
            Moment(Fact.Snowball, "You've brought me a snowball. It's the thought that drips.", "laugh"),
            Moment(Fact.Wet, "You're dripping on the good stones. They've seen worse. They've seen Pip.", "shake", Mention.Ground),
            Moment(Fact.Music, "Was that you playing? Juno tapped a foot. That means it was good.", "clap", Mention.Juno),
            Moment(Fact.Dog, "The dog speaks well of you. It speaks well of everybody, but still.", "nod"),
            Moment(Fact.Again, "Back again. I'd have kept your seat warm, but the cat got there first.", "laugh"),
            Moment(Fact.Storm, "Hold on to your hat. The wind took mine.", "shake"),
            Moment(Fact.Rain, "I like rain. I like a roof even more.", "shrug", Mention.Sky),
            Moment(Fact.Snow, "There's snow on your boots. I went up there too, when my knees were young.", "nod", Mention.Ground),
            Moment(Fact.Morning, "The first light always takes the same seat. I just keep it company.", "stretch", Mention.Sky),
            Moment(Fact.Evening, "Best hour for a bench. The day's done and nobody has asked for anything.", "nod", Mention.Sky),
            Moment(Fact.Night, "I was just going to bed. I've been just going to bed for an hour.", "yawn"),

            Hint(Fact.Mill, "The windmill is west of here, on the hill. Pull the lever beside its door.", Mention.Mill),
            Hint(Fact.Tree, "The old tree in the west forest lost its lights. They never go far from it.", Mention.Tree),
            Tip("boat", "The little boat at the pier belongs to nobody. Take it out. It likes that.", "point", Mention.Sea),

            Story(0, "My mother swore that rock up there was a whale. People were kind about it.", "point", Mention.Whale, not: Fact.Whale),
            Story(0, "A postcard came last week. A whale on the front, no name on the back.", "think"),
            Story(1, "I told Tam about my hat. Tam went red and talked about the weather.", "think", Mention.Tam),
            Story(2, "The cat's started sitting so it faces the mountain. It never faced anything.", "shrug", Mention.Bell),
            Story(3, "I'm keeping count on my fingers. My mother did that too. Same fingers, nearly.", "nod"),
            Story(4, "Tam's gull is nesting in my hat. I've seen it. It suits the gull better.", "laugh", Mention.Tam),
            Story(5, "I took out my good coat. You dress well to meet your mother's whale.", "nod", Mention.Whale, not: Fact.Whale),
            Story(6, "My mother was right all the time. She would tell everybody, every day.", "laugh", Mention.Whale, Fact.Whale),

            Talk("My bench used to be the cat's. We talked about it. I won.", "shake"),
            Talk("I put a coin in the well once. I wished for a well.", "shrug"),
            Talk("That paving stone rocks a little. Third one from the left.", "point", Mention.Ground),
            Talk("I like a long view and a short walk.", "nod"),
            Talk("My sister planted that mint. We have quite enough now.", "shake"),
            Talk("Pip runs past nine times a day. I nod at every other one.", "nod", Mention.Pip),
            Talk("I set the clock by the mill now. The clock's not pleased.", "shake", Mention.Mill, Fact.Mill),
            Talk("I can hear the river from my bed again. It never did know when to stop.", "laugh", needs: Fact.Gate),
            Talk("The big light comes through my curtain at night. I stopped closing the curtain.", "shrug", Mention.Lamp, Fact.Lamp),
            Talk("People ask me about whales now. I send them to Pip. Pip was first.", "nod", Mention.Pip, Fact.Whale),

            Goodbye("I'll be around. At my age one doesn't get far.", "nod"),
            Goodbye("Go on. The whole island is waiting for you."),
            Goodbye("Take care. And look up now and then."),

            Moment(Fact.Visited, "You looked in at my house today. I hope you tried the chair. It likes company.", "laugh"),
            News(Fact.Scarf, "It fits! I had to guess. You can't ask a rock for the size of its neck.", "laugh", Mention.Whale),
            Tip("home", "North-west of the well a house has stood empty for years. The door isn't locked.", "nod"),
            new Line(LineKind.News, Fact.Whale, Fact.Scarf, 0, null, "That scarf is done. Lift it for me? My house has the red letterbox. My back says no.", "point", Mention.Whale)
        };

        // Tam: few words. Has not sailed out of the bay since the lamp went dark, and knows where the hat is.
        static Line[] Tam() => new[]
        {
            News(Fact.Mill, "Sails are turning. That's wind. I'd almost forgotten what the boat's for.", "point", Mention.Mill),
            News(Fact.Stones, "Even the fish heard those stones. They've lined up. I'm trying not to look.", "nod", Mention.Sea),
            News(Fact.Gate, "River's back. The bay tastes different. Don't ask how I know.", "shrug", Mention.Sea),
            News(Fact.Tree, "The old tree is lit again, I hear. The fish will want one too.", "point", Mention.Tree),
            News(Fact.Lamp, "The lamp is lit. Now I can go out at night and still find my own pier.", "cheer", Mention.Lamp),
            News(Fact.Bell, "That bell put a ring on the water. I watched it go all the way out.", "nod", Mention.Sea),
            News(Fact.AllSix, "That's all six. The fish have all gone deep. They know something.", "think", Mention.Sea),
            News(Fact.Whale, "That one can keep the hook.", "point", Mention.Whale),
            News(Fact.Called, "You wave and she comes. Eleven years I've been waving at one fish.", "shake", Mention.Sea),
            News(Fact.Ridden, "You rode her. Don't tell the gull. It already thinks it is better than us.", "laugh", Mention.Whale),

            Moment(Fact.Apple, "An apple. That's my supper, if the gull looks the other way.", "nod"),
            Moment(Fact.Bread, "Bread. Half for me, half for the hook. Don't tell Bram.", "nod"),
            Moment(Fact.Coconut, "A coconut. Caught one of those once. Fought hard, for a coconut.", "laugh"),
            Moment(Fact.Stone, "Good flat stone. Throw it away from my fish, please.", "point", Mention.Sea),
            Moment(Fact.Snowball, "Snow. Down here. You walked fast or it's a very patient snowball.", "shrug"),
            Moment(Fact.Wet, "You've been in. See anything? No? Well. That's fishing.", "laugh"),
            Moment(Fact.Music, "I heard you playing. My line moved with the music. I thought it was a fish.", "nod"),
            Moment(Fact.Dog, "The dog smells of you now. That's better. It used to smell of fish.", "nod"),
            Moment(Fact.Again, "Third time today. The fish don't visit me that often.", "laugh"),
            Moment(Fact.Storm, "In this wind my hook lands two bays away.", "shrug", Mention.Sea),
            Moment(Fact.Rain, "The fish are wet already. They don't mind the rain.", "shrug", Mention.Sea),
            Moment(Fact.Snow, "Snow on your boots. So the mountain is still up there. Good.", "nod", Mention.Bell),
            Moment(Fact.Morning, "The first one up has to clean the nets. I'm always first. Nobody else tries.", "yawn"),
            Moment(Fact.Evening, "The evening is the best time to fish. I say that about every time.", "nod", Mention.Sea),
            Moment(Fact.Night, "Night fishing is like day fishing. But nobody sees that I catch nothing.", "shrug"),

            Hint(Fact.Lamp, "Follow the coast east to the lighthouse. Its lamp is out. Climb up and light it.", Mention.Lamp),
            Hint(Fact.Gate, "The river is dry. Go to the lake and push the big wheel. It opens the gate.", Mention.Gate),
            Tip("islet", "There's a tiny island south-west of here. Palm trees, nobody, and a good hammock.", "point", Mention.Islet),

            Story(0, "I don't sail far at night. Without the big lamp you find the rocks. Once.", "shake", Mention.Lamp, not: Fact.Lamp),
            Story(0, "There's one big fish in this bay. We've met eleven times. It's winning.", "nod", Mention.Sea),
            Story(1, "Wren's hat? It's got a gull in it. I haven't found a good way to say so.", "scratch", Mention.Wren),
            Story(2, "I painted the boat. It looks so good now I'm afraid to get it wet.", "shrug", Mention.Sea),
            Story(3, "Two eggs in the hat now. I can't really ask the gull to give it back.", "shrug", Mention.Wren),
            Story(4, "One of these nights I'm sailing out. Sol says the light will be on me all the way.", "nod", Mention.Lamp, Fact.Lamp),
            Story(5, "Wren knows about the hat. Said to tell the gull it's a good hat. I did.", "laugh", Mention.Wren),
            Story(6, "I had the big fish on the line. Then she flew over and we both let go.", "laugh", Mention.Whale, Fact.Whale),

            Talk("The secret is a good stool.", "nod"),
            Talk("I mend the nets. The crabs undo my work.", "shake"),
            Talk("The gull and I have a deal. It gets my lunch.", "shrug"),
            Talk("No fish is a good reason to stay a little longer.", "nod", Mention.Sea),
            Talk("I saw a hundred silver fish yesterday. I counted them as one.", "shrug", Mention.Sea),
            Talk("Pip asks how deep it is. I say deeper than Pip. That settles it.", "nod", Mention.Pip),
            Talk("Something new in the bay since the river came down. It won't give its name.", "think", Mention.Sea, Fact.Gate),
            Talk("I could stay out later now. The gull says it won't wait up.", "shrug", needs: Fact.Lamp),
            Talk("When that bell rings, all the fish turn left. I've stopped asking.", "shake", Mention.Sea, Fact.Bell),
            Talk("I took my hat off when she went over. So did the gull, in a way.", "laugh", Mention.Whale, Fact.Whale),

            Goodbye("Right. My fish is waiting for me.", "nod"),
            Goodbye("I'll be here. Or a bit to the left."),
            Goodbye("Watch the third board on the pier. It bites.", "nod"),

            // New lines go to the end: what was said before is saved by the number of the line.
            Tip("dolphins", "Dolphins live in deep water. Swim out and wait. If one shows you its fin, hold on.", "point", Mention.Sea)
        };

        // Ines: brisk, sees colours first. One large sheet with the whole island on it, wrong again after every landmark.
        static Line[] Ines() => new[]
        {
            News(Fact.Mill, "The sails are turning. I was painting them. They were so nice and still.", "point", Mention.Mill),
            News(Fact.Stones, "The meadow's gone pink halfway through my green. I'm not complaining. Much.", "point", Mention.Stones),
            News(Fact.Gate, "There's water under the bridge. I've been saving a blue for that.", "clap"),
            News(Fact.Tree, "There's light coming through the bark. I don't own that colour yet.", "point", Mention.Tree),
            News(Fact.Lamp, "One clean line of light on the water. Lovely. Now I have to paint the sea again.", "clap", Mention.Lamp),
            News(Fact.Bell, "The clouds are gone. So that is the shape of the mountain. Nobody knew.", "point", Mention.Bell),
            News(Fact.AllSix, "Everything's awake and nothing matches my painting. I've never been so happy.", "clap", Mention.Sky),
            News(Fact.Whale, "I've had to turn the paper sideways.", "point", Mention.Whale),
            News(Fact.Called, "She came when you waved? I'll wave with the brush. Then at least I look busy.", "wave", Mention.Whale),
            News(Fact.Ridden, "You've seen the island from up there. Is my lake in the right place? Be honest.", "think", Mention.Whale),

            Moment(Fact.Apple, "An apple. I should paint it. I'm not going to paint it.", "laugh"),
            Moment(Fact.Bread, "Bread. Bram's? I'll paint the crust and eat the middle.", "clap"),
            Moment(Fact.Coconut, "A coconut. Round, brown, hairy. I've painted worse faces.", "laugh"),
            Moment(Fact.Stone, "What a good grey. Don't throw it before I've looked at it.", "look"),
            Moment(Fact.Snowball, "A snowball. White on white. That's the hardest thing I know.", "think"),
            Moment(Fact.Wet, "You're dripping. Stay there. That's a very good puddle.", "point", Mention.Ground),
            Moment(Fact.Music, "You've been playing. I can see it in your hands. Blue, mostly.", "nod"),
            Moment(Fact.Dog, "There's dog hair on your sleeve. That's exactly the brown I need.", "point"),
            Moment(Fact.Again, "Third time today. One more and I'll know your ears by heart.", "laugh"),
            Moment(Fact.Storm, "Please stand on that corner of the paper.", "point", Mention.Ground),
            Moment(Fact.Rain, "It's raining on my painting. Now it's a watercolour.", "shrug", Mention.Sky),
            Moment(Fact.Snow, "There's snow on your boots. Don't brush it off. That's a very good white.", "point", Mention.Ground),
            Moment(Fact.Morning, "That peach colour lasts about as long as it takes to mix it.", "point", Mention.Sky),
            Moment(Fact.Evening, "Everything goes gold at once, and I've only got the one gold.", "shrug", Mention.Sky),
            Moment(Fact.Night, "There are six kinds of black in that hill. I've got four of them.", "point", Mention.Bell),

            Hint(Fact.Tree, "The old tree lost its lights in the west forest. Lead every one of them home.", Mention.Tree),
            Hint(Fact.Bell, "There's a big bell on top of the mountain, in the clouds. Nobody rings it.", Mention.Bell),
            Hint(Fact.Stones, "The five stones in the meadow sing when you touch them. Repeat their song.", Mention.Stones),
            Tip("hot_spring", "There's a warm pool up the mountain. Good for feet. Bad for brushes, I checked.", "point", Mention.Bell),

            Story(0, "The whole island on one sheet. That's the idea. The island keeps moving.", "think"),
            Story(0, "I came for a week to paint a windmill that stood still. That was four years ago.", "laugh"),
            Story(1, "I've painted the south side again. It's getting heavy, that side of the paper.", "shrug"),
            Story(2, "Wren sat for me for three hours. I found out later that was just Wren sitting.", "laugh", Mention.Wren),
            Story(3, "I wrote to Sol for the exact colour of the sea. The answer was 'wet'.", "laugh", Mention.Lamp),
            Story(4, "There are four islands under this one now. I can feel them with my thumb.", "think"),
            Story(5, "I've left a hole in the sky. I don't know why. It looked like it needed one.", "think", Mention.Whale, not: Fact.Whale),
            Story(6, "It's finished. The hole in the sky was the right size all along.", "clap", Mention.Whale, Fact.Whale),

            Talk("I start with the shadows. They leave first.", "think"),
            Talk("I washed a brush in my tea again.", "shake"),
            Talk("Look at the edges of the clouds. That's where the light sits.", "point", Mention.Sky),
            Talk("That log has a very good face.", "point", Mention.Camp),
            Talk("Press your thumb on the paper and you get a sheep. A sheep far away.", "shrug"),
            Talk("I painted Bram once. Bram wanted fewer chins. I made the scarf bigger.", "laugh", Mention.Mill),
            Talk("I had no pink left by noon. That meadow uses too much of it.", "laugh", Mention.Stones, Fact.Stones),
            Talk("Rivers don't hold still either. I'm starting to see a pattern.", "shrug", needs: Fact.Gate),
            Talk("From here the snow's four colours. None of them is white.", "point", Mention.Bell, Fact.Bell),
            Talk("She's eleven different greens. I counted, then I gave up and waved.", "wave", Mention.Whale, Fact.Whale),

            Goodbye("Go on, before the colours change."),
            Goodbye("Right. One of us has to dry now, and it isn't me.", "laugh"),
            Goodbye("Come back in a different light."),

            Moment(Fact.Visited, "You've been in my studio. If you left footprints, leave them. They have rhythm.", "clap"),
            News(Fact.Painted, "I hear somebody has put you into my big picture. Good hand, they say.", "clap")
        };

        // Bram: large, warm, hungry on behalf of others. Grinds by hand since the wind stopped, then bakes a loaf for everything that wakes.
        static Line[] Bram() => new[]
        {
            News(Fact.Mill, "That's the sound. Stay a moment. I haven't heard it in years.", "nod", Mention.Mill),
            News(Fact.Stones, "Those stones keep better time than I do. I make my bread to their song now.", "clap", Mention.Stones),
            News(Fact.Gate, "The river mill is turning. There goes my day off.", "laugh", Mention.Gate),
            News(Fact.Tree, "Light in the west forest. Now I can work late. I hoped nobody would notice.", "shrug", Mention.Tree),
            News(Fact.Lamp, "I can see the big light from here. Round and round, and never any flour.", "nod", Mention.Lamp),
            News(Fact.Bell, "One note, and the clouds were gone. Now I know how to dry the grain.", "stretch", Mention.Sky),
            News(Fact.AllSix, "Six awake, six loaves. I've got a seventh in the oven and I don't know why.", "think", Mention.Sky),
            News(Fact.Whale, "A whole meadow on her back. Wonder what the soil's like.", "point", Mention.Whale),
            News(Fact.Called, "You wave and she comes. I tried it with a rolling pin. Pip came.", "laugh", Mention.Whale),
            News(Fact.Ridden, "You've stood in her meadow. Did you see wheat? You'd say if there was wheat.", "think", Mention.Whale),

            Moment(Fact.Apple, "An apple. Give me an hour and a bit of butter and you won't know it.", "clap"),
            Moment(Fact.Bread, "You bring bread to a baker. That's very kind. Or is mine so bad?", "laugh"),
            Moment(Fact.Coconut, "I could mill that. Neither of us would enjoy it.", "shake"),
            Moment(Fact.Stone, "Nice flat stone. A thousand times bigger and I'd have a use for it.", "nod"),
            Moment(Fact.Snowball, "For a second I thought that was flour. My heart went.", "laugh"),
            Moment(Fact.Wet, "You're soaked. Keep off the flour or we'll have to bake you.", "shake"),
            Moment(Fact.Music, "I heard you play. The dough rose. I'm only telling you what happened.", "nod"),
            Moment(Fact.Dog, "Did the dog say it was hungry? It's had two breakfasts that I know of.", "shake"),
            Moment(Fact.Again, "You again. Good. Wheat doesn't talk much.", "clap"),
            Moment(Fact.Storm, "Good weather for a miller. Hold on to something. Not me, I'm working.", "laugh", Mention.Mill),
            Moment(Fact.Rain, "Good for wheat. Awful for flour.", "shrug", Mention.Sky),
            Moment(Fact.Snow, "White footprints, and for once they aren't mine. You've been up the mountain.", "look", Mention.Ground),
            Moment(Fact.Morning, "The dough got up before both of us.", "yawn"),
            Moment(Fact.Evening, "Last sack of the day. It's the same as the first one. My back disagrees.", "stretch"),
            Moment(Fact.Night, "Bread starts a good while before breakfast.", "yawn"),

            Hint(Fact.Mill, "The lever is beside the windmill's door. Pull it. The sails are tired of waiting.", Mention.Mill),
            Hint(Fact.Stones, "Five stones stand north of the village. They sing. Touch them in the same order.", Mention.Stones),
            Tip("swing", "There's a swing on the hill behind the mill. It holds me, so it'll hold you.", "point", Mention.Mill),
            Tip("ducks", "The ducks at the lake love my bread. Take some up to them.", "nod", Mention.Gate),

            Story(0, "The sails won't turn, so I grind by hand. One loaf takes a day. Look at these arms.", "shrug", Mention.Mill, not: Fact.Mill),
            Story(0, "A mouse here owes me a loaf. I've got it in writing. My writing, but still.", "nod"),
            Story(1, "First loaf off the big stones in years. You could've mended a wall with it.", "laugh", needs: Fact.Mill),
            Story(2, "I bake one loaf for each thing that wakes. It seemed rude not to.", "shrug"),
            Story(3, "Pip carries a loaf out to Sol. It leaves here with both ends.", "laugh", Mention.Pip),
            Story(4, "The mouse paid me back. One crumb. I've framed it.", "clap"),
            Story(5, "Wren knocked on my crust and said 'there it is'. I had to sit down.", "nod", Mention.Wren),
            Story(6, "The seventh loaf was for her. The gulls carried it up. Most of it, I'm sure.", "point", Mention.Whale, Fact.Whale),

            Talk("Warm bread needs very little conversation.", "nod"),
            Talk("Every sack weighs a bit more on the way home.", "stretch"),
            Talk("Rub a grain between your fingers. Hard as a tooth.", "think"),
            Talk("The best part of baking is the first five minutes afterwards.", "clap"),
            Talk("Flour gets everywhere. I found some in my other flour.", "shrug"),
            Talk("Ines painted me in a bigger scarf. It hides a chin or two. Now I want one.", "scratch"),
            Talk("The left sail creaks. That's Wren's father's work. I won't touch it.", "nod", Mention.Mill, Fact.Mill),
            Talk("I whistle the stones' tune when I sift. The mouse has asked me to stop.", "laugh", needs: Fact.Stones),
            Talk("Two mills are running. I made a plan. The mills haven't read it.", "shrug", needs: Fact.Gate | Fact.Mill),
            Talk("I look up more these days. I've walked into the wheat twice.", "laugh", Mention.Whale, Fact.Whale),

            Goodbye("Back to it. And eat something."),
            Goodbye("Go on. I've got a sack looking at me.", "nod"),
            Goodbye("Mind the step at the mill. It was there before the mill.", "nod"),

            Moment(Fact.Visited, "You looked in at my house today. I hope you took a loaf. That's what it's for.", "laugh")
        };

        // Sol: exact, writes everything down. The lamp went out on this watch.
        static Line[] Sol() => new[]
        {
            News(Fact.Mill, "Wind in the sails. That's the first in years. I wrote it down twice.", "point", Mention.Mill),
            News(Fact.Stones, "The meadow is full of flowers. I looked so long that I forgot to write it down.", "nod", Mention.Stones),
            News(Fact.Gate, "The river reaches the sea again. You can see the line where they meet.", "point", Mention.Sea),
            News(Fact.Tree, "Green light in the west. That's new. I've given it a page.", "point", Mention.Tree),
            News(Fact.Lamp, "It's lit. Look at them heading out. They know there's a light to come home to.", "point", Mention.Sea),
            News(Fact.Bell, "I can see the summit from here again. I waved. It's a habit now.", "wave", Mention.Bell),
            News(Fact.AllSix, "All six. And now the needle of my compass points up.", "think", Mention.Whale),
            News(Fact.Whale, "I'll have to put her on the map. In pencil.", "point", Mention.Whale),
            News(Fact.Called, "She turned when you waved. I noted the time, the wind and my own surprise.", "nod", Mention.Whale),
            News(Fact.Ridden, "You rode her. I have to write that down. How high? How fast? Sign here, please.", "bow", Mention.Whale),

            Moment(Fact.Apple, "An apple. I'll have it at the top. Food tastes better after that many steps.", "bow"),
            Moment(Fact.Bread, "Bram's bread, and it still has both ends. You're clearly not Pip.", "clap"),
            Moment(Fact.Coconut, "A coconut. It came a long way over the sea. I'll write that down.", "think"),
            Moment(Fact.Stone, "A skipping stone. Go ahead. I'll count. I was going to count anyway.", "nod", Mention.Sea),
            Moment(Fact.Snowball, "Snow, down here by the sea. Nobody will believe me.", "think"),
            Moment(Fact.Wet, "You've been swimming. How deep was it? Never mind. I'll write 'wet'.", "nod"),
            Moment(Fact.Music, "I heard that from out here. Sound carries over water. So do wrong notes.", "nod", Mention.Sea),
            Moment(Fact.Dog, "Dog hair on your left sleeve. The dog visits me on Thursdays. Always.", "nod"),
            Moment(Fact.Again, "Third visit today. I've started a page for you.", "bow"),
            Moment(Fact.Storm, "The railings whistle in this wind. It's a D. Juno checked.", "look", Mention.Lamp),
            Moment(Fact.Rain, "Raindrops on the glass. A hundred little seas.", "nod", Mention.Lamp),
            Moment(Fact.Snow, "Snow on both boots. I'll put you down as weather.", "nod", Mention.Ground),
            Moment(Fact.Morning, "There's a minute when the sea's brighter than the sky. I set my watch by it.", "point", Mention.Sea),
            Moment(Fact.Evening, "Time for the lamp. Lit or not, I stand here. It's the least I can do.", "nod", Mention.Lamp),
            Moment(Fact.Night, "I keep a spare name or two for the stars.", "point", Mention.Sky),

            Hint(Fact.Lamp, "Climb the stairs of the lighthouse. Then turn the lamp wheel at the top.", Mention.Lamp),
            Hint(Fact.Bell, "The bell is on the snowy mountain in the north. It used to clear the sky.", Mention.Bell),
            Tip("viewpoint", "The golden cliffs are north of here. Once the big bell rings, the wind holds you up.", "point", Mention.Cliffs),

            Story(0, "Ninety-eight steps. Wait. I left out the turn.", "think", Mention.Lamp),
            Story(0, "The lamp went out on my watch. Page 212. I still read that page every evening.", "shake", Mention.Lamp, not: Fact.Lamp),
            Story(1, "A hundred and seven. No, I counted the landing twice.", "think", Mention.Lamp),
            Story(1, "Lit, 'and then I sat down for a bit'. That's the whole entry. Page 213.", "nod", Mention.Lamp, Fact.Lamp),
            Story(2, "A hundred and four. I've written it down this time.", "nod", Mention.Lamp),
            Story(3, "Pip delivers my bread. It loses one end somewhere around the beach.", "laugh"),
            Story(4, "One of these nights Tam sails out. I'll keep the light on that boat all the way.", "point", Mention.Sea, Fact.Lamp),
            Story(6, "She flew past the tower. I waved. I forgot to write down the time.", "bow", Mention.Whale, Fact.Whale),

            Talk("Three boats out there. In the dark they wink back at the light. Twice. I counted.", "nod", Mention.Sea, Fact.Lamp),
            Talk("The horizon looks level. I check.", "look", Mention.Sea),
            Talk("I polish the glass from the middle out.", "nod", Mention.Lamp),
            Talk("There's a chip in the third step shaped like a pear.", "point", Mention.Ground),
            Talk("Sometimes the farthest sail is a cloud.", "look", Mention.Sea),
            Talk("Ines writes to ask what colour the sea is. I measured. It's wet.", "nod"),
            Talk("With the mill turning I can read the wind from here. I used to lick a finger.", "point", Mention.Mill, Fact.Mill),
            Talk("There are more stars up there than I've got names for. Come and count.", "nod", Mention.Sky, Fact.Lamp),
            Talk("The light passes Wren's window at ten. I turn it down a little. Don't tell Wren.", "nod", Mention.Lamp, Fact.Lamp),
            Talk("I have a new page: 'Whale, passing.' It's the best page I've got.", "nod", Mention.Whale, Fact.Whale),

            Goodbye("Go on. I'll write down when you left."),
            Goodbye("That's everything. The rest is horizon.", "nod"),
            Goodbye("Good wind to you. I measured it. It really is good.")
        };

        // Juno: hears instruments everywhere. A song with holes in it, and the island fills them one after the other.
        static Line[] Juno() => new[]
        {
            News(Fact.Mill, "The sails give us a beat. A slow one. I can work with slow.", "nod", Mention.Mill),
            News(Fact.Stones, "Finally, somebody else who knows the tune.", "clap", Mention.Stones),
            News(Fact.Gate, "There's the bass. All the way down from the lake.", "nod", Mention.Gate),
            News(Fact.Tree, "The forest hums again. Very low. Put a hand on the bench, you'll feel it.", "nod", Mention.Tree),
            News(Fact.Lamp, "The big light keeps the beat. It never hurries. I could learn from that.", "nod", Mention.Lamp),
            News(Fact.Bell, "I'm going to let that last note hang there a while.", "look", Mention.Bell),
            News(Fact.AllSix, "Now the whole band plays. But I can still hear one part missing.", "think", Mention.Whale),
            News(Fact.Whale, "I can feel that note in my chest. So that's who had the last part.", "cheer", Mention.Whale),
            News(Fact.Called, "One wave, and she comes right on time. My drummers never did.", "laugh", Mention.Whale),
            News(Fact.Ridden, "You sat on the singer. How was the sound up there? Low, I bet.", "clap", Mention.Whale),

            Moment(Fact.Apple, "An apple. What a good sound. That goes into my song.", "clap"),
            Moment(Fact.Bread, "Hold it to your ear. The crust sings. Bram bakes in time.", "nod"),
            Moment(Fact.Coconut, "A coconut. Two halves and I've got a horse in the song.", "laugh"),
            Moment(Fact.Stone, "Throw it and count. One two three, one two three. It dances over the water.", "throw"),
            Moment(Fact.Snowball, "A snowball. The quietest drum there is.", "nod"),
            Moment(Fact.Wet, "You're dripping in time with my song. Don't stop.", "nod", Mention.Ground),
            Moment(Fact.Music, "That was you. I liked the gaps best. That's where the tune lives.", "clap"),
            Moment(Fact.Dog, "The dog keeps the beat with its tail. Better than Bram.", "laugh"),
            Moment(Fact.Again, "Once is a visit. Three times is a chorus.", "laugh"),
            Moment(Fact.Storm, "The wind plays both hands at once.", "shrug", Mention.Sky),
            Moment(Fact.Rain, "The roofs play along when it rains. They are better than me.", "nod", Mention.Square),
            Moment(Fact.Snow, "You've been up in the snow. It makes every sound soft, doesn't it?", "nod", Mention.Bell),
            Moment(Fact.Morning, "The birds have started without me.", "stretch", Mention.Sky),
            Moment(Fact.Evening, "This is when it sounds best. Everything else finally stops talking.", "nod", Mention.Sky),
            Moment(Fact.Night, "Softly now. Some people sleep.", "nod"),

            Hint(Fact.Stones, "The five stones north of the village play a short song. Play it back to them.", Mention.Stones),
            Hint(Fact.Gate, "Hear that? No river. Go to the lake, north-east, and push the big wheel around.", Mention.Gate),
            Tip("music", "There's always one instrument free. Play any note. I'll make it sound good.", "nod"),
            Tip("frog", "The frogs on the lake sing in the evening. It costs nothing.", "point", Mention.Gate),

            Story(0, "I've got a song with holes in it. I play round them. You get used to it.", "shrug", not: Fact.AllSix),
            Story(0, "I learnt this bit from a loose window. The window played it better.", "laugh"),
            Story(1, "That's one hole less in the song. Wren hummed along this time. Out loud.", "clap", Mention.Wren),
            Story(2, "I thought I wrote this tune. I think I only overheard it.", "think"),
            Story(3, "It used to be a song about me. Now it's about here. It's a better song.", "nod", Mention.Square),
            Story(4, "Pip wants a part for the rock. I said rocks don't sing. Pip just looked at me.", "laugh", Mention.Pip, not: Fact.Whale),
            Story(5, "I know all of it but the end. I stop, and it feels like somebody breathes in.", "think", Mention.Whale, not: Fact.Whale),
            Story(6, "I played it to the end. She took the last line. I just listened.", "nod", Mention.Whale, Fact.Whale),

            Talk("Silence is a good note too.", "nod"),
            Talk("Sometimes I play just to see who taps a foot.", "nod", Mention.Square),
            Talk("Wood remembers the rain. Listen to the low notes.", "think"),
            Talk("The cat likes the quiet bits.", "shrug"),
            Talk("Tam whistles one note all day. It's the right one, which is annoying.", "shake", Mention.Tam),
            Talk("I tried to write down how Pip runs. It was too fast. My hand hurts.", "laugh", Mention.Pip),
            Talk("The mill's half a beat behind me. Or I'm ahead. We don't discuss it.", "shrug", Mention.Mill, Fact.Mill),
            Talk("The middle stone sings a bit too low. I like it best.", "laugh", Mention.Stones, Fact.Stones),
            Talk("At night I play for the big light. It always comes back to listen.", "nod", Mention.Lamp, Fact.Lamp),
            Talk("I've tuned everything down a little. She won't come up, so I went down.", "nod", Mention.Whale, Fact.Whale),

            Goodbye("Off you go. I'll keep the beat."),
            Goodbye("That's the end of the verse.", "bow"),
            Goodbye("Leave while it's quiet. That's good style.", "nod"),

            Moment(Fact.Visited, "You were in my room today. Did you say hello to the piano? It likes that.", "nod")
        };

        // Pip: fast, sure of everything. Has always said that the rock in the sky breathes.
        static Line[] Pip() => new[]
        {
            News(Fact.Mill, "I tried to race the sails. They keep taking the short way.", "point", Mention.Mill),
            News(Fact.Stones, "Did you see all those flowers come up at once? One came up under my shoe.", "clap", Mention.Stones),
            News(Fact.Gate, "I put a stick in the river and it beat me to the sea. I want a rematch.", "point", Mention.Sea),
            News(Fact.Tree, "The big tree's lit up. No hiding there now. I've got other places.", "point", Mention.Tree),
            News(Fact.Lamp, "The light runs round and round and isn't even out of breath. I want a race.", "laugh", Mention.Lamp),
            News(Fact.Bell, "I counted three echoes. One might've been me.", "cheer", Mention.Bell),
            News(Fact.AllSix, "That's all six and the rock moved. It did. Go and look at it. Go on.", "point", Mention.Whale),
            News(Fact.Whale, "I knew it. Rocks don't have tails.", "cheer", Mention.Whale),
            News(Fact.Called, "It comes if you wave? I've been shouting. For years.", "wave", Mention.Whale),
            News(Fact.Ridden, "You were on it? On it? Did it breathe? I said it breathes.", "cheer", Mention.Whale),

            Moment(Fact.Apple, "For me? I'll eat it running. It goes down faster.", "clap"),
            Moment(Fact.Bread, "Is that for Sol? I usually take one end. For the delivery.", "laugh"),
            Moment(Fact.Coconut, "Shake it. There's a bit of sea inside. That's just true.", "nod"),
            Moment(Fact.Stone, "My best is five. Six, if you count the crab.", "throw"),
            Moment(Fact.Snowball, "Don't throw it at me. Do throw it at me.", "laugh"),
            Moment(Fact.Wet, "You went in with your clothes on. When I do that it's a whole conversation.", "laugh"),
            Moment(Fact.Music, "Was that you? It was good. The end took a while.", "clap"),
            Moment(Fact.Dog, "The dog likes me best. It only lets you pet it to be polite.", "shake"),
            Moment(Fact.Again, "You're back. Did you forget something or are you just slow?", "laugh"),
            Moment(Fact.Storm, "Run this way. It's downhill in the air.", "point"),
            Moment(Fact.Rain, "The rain's best over by the well. I've tested it everywhere.", "point", Mention.Ground),
            Moment(Fact.Snow, "You've got snow on you. From the top? Is there any left?", "clap", Mention.Bell),
            Moment(Fact.Morning, "Nobody's put footprints in today yet. I'm on it.", "cheer"),
            Moment(Fact.Evening, "I'm not tired. This is what my face does.", "yawn"),
            Moment(Fact.Night, "I'm on my way to bed. The long way.", "yawn"),

            Hint(Fact.Tree, "The old tree lost its lights in the west forest. I bet it misses them.", Mention.Tree),
            Hint(Fact.Stones, "Run north from here. The big stones sing. You have to copy their song.", Mention.Stones),
            Tip("mushroom", "Jump on the big red mushrooms in the west forest. You go high. Really high.", "point", Mention.Tree),
            Tip("fox", "A fox lives at the edge of the forest. It hides better than me. A bit better.", "point", Mention.Tree),

            Story(0, "That rock up there breathes. I've seen it. Go on, laugh. Everyone does.", "point", Mention.Whale, not: Fact.Whale),
            Story(0, "Wren didn't laugh about the rock. Wren gave me a biscuit and said 'go on'.", "nod", Mention.Wren),
            Story(1, "I'm collecting proof. So far it's two drawings and a very strong feeling.", "nod", not: Fact.Whale),
            Story(2, "I measured the rock with my thumb. It's lower than last week. Or I've grown.", "think", Mention.Whale, not: Fact.Whale),
            Story(3, "I carry bread to Sol. It's a long way. Bread gets smaller over distance.", "shrug", Mention.Lamp),
            Story(4, "Juno says rocks don't sing. Juno also says windows do. So.", "shrug", Mention.Juno, not: Fact.Whale),
            Story(5, "If it wakes up I'm not going to say I told you so. I'm going to shout it.", "laugh", Mention.Whale, not: Fact.Whale),
            Story(6, "Everybody believes me now. It's odd. I might have to start on the moon.", "think", Mention.Sky, Fact.Whale),

            Talk("That wasn't a trip. I was turning.", "shake"),
            Talk("There was something quick in the grass today. Not as quick as me.", "point", Mention.Ground),
            Talk("I can get round the well before my shadow.", "cheer"),
            Talk("The cat knows a shortcut through a fence.", "point", Mention.Square),
            Talk("I only sit down to tie my shoes.", "shrug"),
            Talk("Tam says there's one fish. I've counted two. One of them was a boot.", "shrug", Mention.Tam),
            Talk("I lay under the sails till I got dizzy. I'd do it again.", "laugh", Mention.Mill, Fact.Mill),
            Talk("I've got a whole fleet of sticks now. Most of them are at sea.", "clap", Mention.Sea, Fact.Gate),
            Talk("If you stand still the light goes right over you. I've never managed it.", "shrug", Mention.Lamp, Fact.Lamp),
            Talk("I'm teaching it my name. It's a slow learner. It's very big, though.", "wave", Mention.Whale, Fact.Whale),

            Goodbye("Got to go. I'm late for running.", not: Fact.AtHome),
            Goodbye("Bye. Watch how fast I leave.", not: Fact.AtHome),
            Goodbye("I'm off. You can chase me if you like.", "laugh", not: Fact.AtHome),

            Moment(Fact.Visited, "You were in my room! Did the marble ring the bell? It has to ring the bell.", "cheer"),
            News(Fact.Scarf, "The whale has a scarf on! I always said it looked cold.", "point", Mention.Whale),
            Goodbye("That's all. Talking makes my legs itch.", "wave", needs: Fact.AtHome)
        };

        /// <summary>What they call out from their own chair when the player comes in, one after the other.</summary>
        public static string[] AtHome(Neighbour who) => who switch
        {
            Neighbour.Wren => new[] { "Come in, come in. Mind the scarf. I've lost sight of where it ends.", "Put the kettle on, would you? It listens better to the young.", "Sit down. The floor is free, and it's a very good floor." },
            Neighbour.Pip => new[] { "You found my room! Mind the track. It goes everywhere.", "The bed can do two hundred hops. Then I fell asleep.", "I'm not tired. This is just how I sit." },
            Neighbour.Bram => new[] { "You smelled the bread. Everybody smells the bread.", "Take one from the oven. Mind your fingers, they aren't baked yet.", "The dough has to be pushed. It thinks it's your friend. It is." },
            Neighbour.Juno => new[] { "Sit. Listen. Not to me. To the room.", "The piano is small because the door was.", "Play something wrong. I've had right all day." },
            _ => null
        };

        /// <summary>They come home in the evening, and the player is there already. taken: and sits in their chair.</summary>
        public static string Surprised(Neighbour who, bool taken) => who switch
        {
            Neighbour.Wren when taken => "You've found the good chair. Stay, stay. I'll stand and feel noble.",
            Neighbour.Wren => "A light in my window, and a guest. That's my favourite way to come home.",
            Neighbour.Pip => "That's MY room! You can stay. Did you try the marbles?",
            Neighbour.Bram => "Ah, company. Don't tell me the bread's gone. Is the bread gone?",
            Neighbour.Juno => "Somebody's home, and for once it isn't me. Good.",
            _ => null
        };

        /// <summary>What is said when two of them pass each other, and the answer, for whoever happens to hear it. Null when they only nod.</summary>
        public static string Passing(Neighbour a, Neighbour b, out Neighbour speaker, out string answer)
        {
            if (a > b) (a, b) = (b, a);
            speaker = a;
            answer = null;
            switch (a, b)
            {
                case (Neighbour.Wren, Neighbour.Tam): speaker = b; answer = "You've gone red again, Tam."; return "Wren. Lovely day. No reason.";
                case (Neighbour.Wren, Neighbour.Bram): answer = "That's just what I look like."; return "Bram. You've got flour on your everything.";
                case (Neighbour.Wren, Neighbour.Juno): answer = "They're all the slow one, Wren."; return "Juno. The slow one again later, please.";
                case (Neighbour.Wren, Neighbour.Pip): answer = "I tried it. It takes ages."; return "Pip. Try walking. Just to see what it's like.";
                case (Neighbour.Tam, Neighbour.Bram): answer = "Not since you last asked."; return "Bram. Any bread that's past helping?";
                case (Neighbour.Tam, Neighbour.Juno): answer = "The second one was a mistake. Thank them."; return "Juno. The fish liked the second one.";
                case (Neighbour.Tam, Neighbour.Pip): answer = "It's helping."; return "Pip. Put the crab back.";
                case (Neighbour.Bram, Neighbour.Juno): answer = "Then bake it slowly."; return "Juno. That tune's got into my dough.";
                case (Neighbour.Bram, Neighbour.Pip): answer = "What if it falls off by itself?"; return "Pip. Both ends this time.";
                case (Neighbour.Juno, Neighbour.Pip): answer = "You're dragging."; return "Pip. You're rushing.";
                default: return null;
            }
        }
    }
}
